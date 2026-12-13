# Smoke test for the WebForms sample site.
$base = "http://localhost:5177"
$tmp = $env:TEMP

function Get-Html($path) {
    $out = Join-Path $tmp ("wf_" + [IO.Path]::GetRandomFileName() + ".html")
    $code = curl.exe -s -o $out -w "%{http_code}" ($base + $path)
    $html = Get-Content $out -Raw
    return @{ Code = $code; Html = $html }
}

function Post-Html($path, $fields) {
    $curlArgs = @("-s", "-o", (Join-Path $tmp "wf_post.html"), "-w", "%{http_code}", ($base + $path), "-X", "POST")
    foreach ($k in $fields.Keys) {
        $curlArgs += "--data-urlencode"
        $curlArgs += ("{0}={1}" -f $k, $fields[$k])
    }
    $code = curl.exe @curlArgs
    $html = Get-Content (Join-Path $tmp "wf_post.html") -Raw
    return @{ Code = $code; Html = $html }
}

# Classic post-back form fields extracted from a rendered page.
function Get-PostBackFields($html) {
    return @{
        "__VIEWSTATE"       = [regex]::Match($html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value
        "__EVENTVALIDATION" = [regex]::Match($html, 'name="__EVENTVALIDATION"[^>]*value="([^"]*)"').Groups[1].Value
    }
}

function Check($name, $cond) {
    if ($cond) { Write-Output "  [OK] $name" } else { Write-Output "  [FAIL] $name"; $script:failures++ }
}

$failures = 0

Write-Output "== GET /Default.aspx =="
$r = Get-Html "/Default.aspx"
Check "HTTP 200" ($r.Code -eq "200")
Check "master page + title" ($r.Html -match "WebForms Sample")
Check "master footer (master Page_Load)" ($r.Html -match "Requests:")
Check "first load state" ($r.Html -match "first page load")
Check "buttons and view state" ($r.Html -match "__doPostBack" -and $r.Html -match "__VIEWSTATE")
Check "sitemap menu rendered" ($r.Html -match "wf-menu" -and $r.Html -match 'href="/Data.aspx"')
Check "login status link" ($r.Html -match "Log In")

$vs = [regex]::Match($r.Html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value

Write-Output "== POST /Default.aspx (Greet button) =="
$dec = [System.Net.WebUtility]::HtmlDecode($r.Html)
$greetTarget = [regex]::Match($dec, "__doPostBack\('([^']*GreetButton)',''\)").Groups[1].Value
$nameField = [regex]::Match($r.Html, 'name="([^"]*NameBox)"').Groups[1].Value
Check "names extracted from HTML" ($greetTarget -and $nameField)
$fields = Get-PostBackFields $r.Html
$fields["__EVENTTARGET"] = $greetTarget
$fields["__EVENTARGUMENT"] = ""
$fields[$nameField] = "Mundo"
$r2 = Post-Html "/Default.aspx" $fields
$decoded = [System.Net.WebUtility]::HtmlDecode($r2.Html)
Check "HTTP 200" ($r2.Code -eq "200")
Check "codebehind Click event" ($decoded -match "Welcome to WebForms")
Check "post-back detected" ($decoded -match "POST-BACK")
Check "new view state" ($r2.Html -match '__VIEWSTATE')

Write-Output "== GET /Data.aspx =="
$r3 = Get-Html "/Data.aspx"
$d3 = [System.Net.WebUtility]::HtmlDecode($r3.Html)
Check "HTTP 200" ($r3.Code -eq "200")
Check "Repeater + Eval" ($d3 -match "Keyboard" -and $d3 -match "Monitor")
Check "GridView with columns" ($d3 -match "Featured" -and $d3 -match "Price")
Check "DataList" ($d3 -match "pick")
Check "command link" ($r3.Html -match "__doPostBack")

$vs3 = [regex]::Match($r3.Html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value
$target = [regex]::Match($d3, "__doPostBack\('([^']*SelectProduct)',''\)").Groups[1].Value
Check "Repeater post-back target" ($target -match "SelectProduct")

Write-Output "== POST /Data.aspx (Repeater ItemCommand) =="
$fields = Get-PostBackFields $r3.Html
$fields["__EVENTTARGET"] = $target
$fields["__EVENTARGUMENT"] = ""
$r4 = Post-Html "/Data.aspx" $fields
$d4 = [System.Net.WebUtility]::HtmlDecode($r4.Html)
Check "ItemCommand executed" ($d4 -match "you selected")
Check "data restored from view state" ($d4 -match "Keyboard")

Write-Output "== GET /Valid.aspx =="
$r5 = Get-Html "/Valid.aspx"
Check "HTTP 200" ($r5.Code -eq "200")
Check "validators + client-side JS" ($r5.Html -match "Page_ClientValidate" -and $r5.Html -match "WebForms_AddValidator")
Check "validation summary" ($r5.Html -match "WebForms_AddSummary")

$vs5 = [regex]::Match($r5.Html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value
Write-Output "== POST /Valid.aspx (server-side validation) =="
$dec5 = [System.Net.WebUtility]::HtmlDecode($r5.Html)
$submitTarget = [regex]::Match($dec5, "__doPostBack\('([^']*SubmitButton)',''\)").Groups[1].Value
$emailField = [regex]::Match($r5.Html, 'name="([^"]*EmailBox)"').Groups[1].Value
$ageField = [regex]::Match($r5.Html, 'name="([^"]*AgeBox)"').Groups[1].Value
$fields = Get-PostBackFields $r5.Html
$fields["__EVENTTARGET"] = $submitTarget
$fields["__EVENTARGUMENT"] = ""
$fields[$emailField] = ""
$fields[$ageField] = ""
$r6 = Post-Html "/Valid.aspx" $fields
$d6 = [System.Net.WebUtility]::HtmlDecode($r6.Html)
Check "validation failed as expected" ($d6 -match "required")
Check "Page.IsValid = false in handler" (-not ($d6 -match "Valid registration"))

Write-Output "== GET /About.aspx =="
$r7 = Get-Html "/About.aspx"
Check "HTTP 200" ($r7.Code -eq "200")
Check "master content" ($r7.Html -match "About this framework")

$vs7 = [regex]::Match($r7.Html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value
$dec7 = [System.Net.WebUtility]::HtmlDecode($r7.Html)
$aboutTarget = [regex]::Match($dec7, "__doPostBack\('([^']*AboutButton)',''\)").Groups[1].Value
$fields = Get-PostBackFields $r7.Html
$fields["__EVENTTARGET"] = $aboutTarget
$fields["__EVENTARGUMENT"] = ""
$r8 = Post-Html "/About.aspx" $fields
$d8 = [System.Net.WebUtility]::HtmlDecode($r8.Html)
Check "master cast + Web.config" ($d8 -match "SiteName: WebForms Sample" -and $d8 -match "available")

Write-Output "== GET /Controls.aspx (user controls) =="
$r10 = Get-Html "/Controls.aspx"
$d10 = [System.Net.WebUtility]::HtmlDecode($r10.Html)
Check "HTTP 200" ($r10.Code -eq "200")
Check "user controls rendered" ($d10 -match "Counter A" -and $d10 -match "Counter B" -and $d10 -match "Reusable UI")
Check "post-back links inside controls" ($r10.Html -match "__doPostBack")
Check "custom composite control (StarRating)" ($d10 -match "star-rating")

Write-Output "== POST /Controls.aspx (counter + custom events) =="
$dec10 = [System.Net.WebUtility]::HtmlDecode($r10.Html)
$incTarget = [regex]::Match($dec10, "__doPostBack\('([^']*CtrA[^']*Inc)',''\)").Groups[1].Value
$fields = Get-PostBackFields $r10.Html
$fields["__EVENTTARGET"] = $incTarget
$fields["__EVENTARGUMENT"] = ""
$r11 = Post-Html "/Controls.aspx" $fields
$d11 = [System.Net.WebUtility]::HtmlDecode($r11.Html)
Check "counter A incremented (Step=2)" ($d11 -match "Counter A: 2")
Check "counter B keeps its own state" ($d11 -match "Counter B: 0")
Check "custom event handler on the page" ($d11 -match "Counter A was hit")

$cardTarget = [regex]::Match($dec10, "__doPostBack\('([^']*Card1[^']*SelectLink)',''\)").Groups[1].Value
$fields = Get-PostBackFields $r10.Html
$fields["__EVENTTARGET"] = $cardTarget
$fields["__EVENTARGUMENT"] = ""
$r12 = Post-Html "/Controls.aspx" $fields
$d12 = [System.Net.WebUtility]::HtmlDecode($r12.Html)
Check "user control custom event (CardSelected)" ($d12 -match "Card1 was selected")

Write-Output "== GET /Edit.aspx (GridView editing + FormView) =="
$r13 = Get-Html "/Edit.aspx"
$d13 = [System.Net.WebUtility]::HtmlDecode($r13.Html)
Check "HTTP 200" ($r13.Code -eq "200")
Check "grid with edit links" ($d13 -match "Keyboard" -and $d13 -match "edit")
Check "FormView insert form" ($d13 -match "add product")

Write-Output "== POST /Edit.aspx (edit + update + insert) =="
$dec13 = [System.Net.WebUtility]::HtmlDecode($r13.Html)
$editTarget = [regex]::Match($dec13, "__doPostBack\('([^']*)',''\)[^>]*>\s*edit\s*</a>").Groups[1].Value
$fields = Get-PostBackFields $r13.Html
$fields["__EVENTTARGET"] = $editTarget
$fields["__EVENTARGUMENT"] = ""
$r14 = Post-Html "/Edit.aspx" $fields
$d14 = [System.Net.WebUtility]::HtmlDecode($r14.Html)
Check "row enters edit mode" ($d14 -match "update" -and $d14 -match 'value="Keyboard"')

$textBox = [regex]::Match($r14.Html, 'name="([^"]*)"[^>]*value="Keyboard"').Groups[1].Value
$dec14 = [System.Net.WebUtility]::HtmlDecode($r14.Html)
$updateTarget = [regex]::Match($dec14, "__doPostBack\('([^']*)',''\)[^>]*>\s*update\s*</a>").Groups[1].Value
$fields = Get-PostBackFields $r14.Html
$fields["__EVENTTARGET"] = $updateTarget
$fields["__EVENTARGUMENT"] = ""
$fields[$textBox] = "Keyboard Pro"
$r15 = Post-Html "/Edit.aspx" $fields
$d15 = [System.Net.WebUtility]::HtmlDecode($r15.Html)
Check "row updated (RowUpdated event)" ($d15 -match "Keyboard Pro" -and $d15 -match "Updated row 1")

$nameBox = [regex]::Match($r15.Html, 'name="([^"]*NewName)"').Groups[1].Value
$priceBox = [regex]::Match($r15.Html, 'name="([^"]*NewPrice)"').Groups[1].Value
$dec15 = [System.Net.WebUtility]::HtmlDecode($r15.Html)
$insertTarget = [regex]::Match($dec15, "__doPostBack\('([^']*)',''\)[^>]*>\s*add product\s*</a>").Groups[1].Value
$fields = Get-PostBackFields $r15.Html
$fields["__EVENTTARGET"] = $insertTarget
$fields["__EVENTARGUMENT"] = ""
$fields[$nameBox] = "Webcam"
$fields[$priceBox] = "79.90"
$r16 = Post-Html "/Edit.aspx" $fields
Check "FormView insert (Bind two-way)" ([System.Net.WebUtility]::HtmlDecode($r16.Html) -match "Product inserted")

Write-Output "== GET /Ajax.aspx (UpdatePanel + Wizard + Trace) =="
$r17 = Get-Html "/Ajax.aspx"
Check "HTTP 200" ($r17.Code -eq "200")
Check "async script + panel" ($r17.Html -match "__wfAsyncInstalled" -and $r17.Html -match "Count: 0")
Check "trace report rendered" ($r17.Html -match "Trace Information")

Write-Output "== POST /Ajax.aspx (async partial update) =="
$dec17 = [System.Net.WebUtility]::HtmlDecode($r17.Html)
$incTarget = [regex]::Match($dec17, "__doPostBack\('([^']*Inc)',''\)").Groups[1].Value
$fields = Get-PostBackFields $r17.Html
$fields["__EVENTTARGET"] = $incTarget
$fields["__EVENTARGUMENT"] = ""
$fields["__ASYNCPOST"] = "true"
$r18 = Post-Html "/Ajax.aspx" $fields
Check "async JSON payload" ($r18.Html.Trim().StartsWith("{"))
Check "panel updated without full page" ($r18.Html -match "Count: 1")

Write-Output "== POST /Ajax.aspx (wizard navigation) =="
$wizardTarget = [regex]::Match($dec17, "__doPostBack\('([^']*)','Next'\)").Groups[1].Value
$fields = Get-PostBackFields $r17.Html
$fields["__EVENTTARGET"] = $wizardTarget
$fields["__EVENTARGUMENT"] = "Next"
$r19 = Post-Html "/Ajax.aspx" $fields
$d19 = [System.Net.WebUtility]::HtmlDecode($r19.Html)
Check "wizard advanced to step 2" ($d19 -match "Confirm" -and $d19 -match "Hello,")

Write-Output "== Login flow (/Login.aspx) =="
$r20 = Get-Html "/Login.aspx"
Check "HTTP 200" ($r20.Code -eq "200")
Check "login form" ($r20.Html -match "Remember me")

$dec20 = [System.Net.WebUtility]::HtmlDecode($r20.Html)
$userBox = [regex]::Match($r20.Html, 'name="([^"]*UserName)"').Groups[1].Value
$passBox = [regex]::Match($r20.Html, 'name="([^"]*Password)"').Groups[1].Value
$loginTarget = [regex]::Match($dec20, "__doPostBack\('([^']*LoginButton)',''\)").Groups[1].Value
Check "login fields extracted" ($userBox -and $passBox -and $loginTarget)

$jar = Join-Path $tmp "wf_cookies.txt"
Remove-Item $jar -ErrorAction SilentlyContinue
$fields = Get-PostBackFields $r20.Html
$fields["__EVENTTARGET"] = $loginTarget
$fields["__EVENTARGUMENT"] = ""
$fields[$userBox] = "demo"
$fields[$passBox] = "demo"
$curlArgs = @("-s", "-o", (Join-Path $tmp "wf_login_post.html"), "-w", "%{http_code}", "-c", $jar, ($base + "/Login.aspx"), "-X", "POST")
foreach ($k in $fields.Keys) { $curlArgs += "--data-urlencode"; $curlArgs += ("{0}={1}" -f $k, $fields[$k]) }
$loginCode = curl.exe @curlArgs
Check "login redirects after authenticate" ($loginCode -eq "302")

$r21 = curl.exe -s -b $jar ($base + "/Default.aspx")
Check "signed-in header (LoginName + LoginStatus)" ($r21 -match "Hello, demo" -and $r21 -match "Log Out")

Write-Output "== Cache page (/Cache.aspx, OutputCache + Substitution) =="
$out1 = Join-Path $tmp "wf_cache1.html"; $hdr1 = Join-Path $tmp "wf_cache1.hdr"
curl.exe -s -o $out1 -D $hdr1 ($base + "/Cache.aspx") | Out-Null
$htmlC1 = Get-Content $out1 -Raw
Check "first request not cached" (-not (Select-String -Path $hdr1 -Pattern "X-WebForms-Cache: hit"))
Start-Sleep -Seconds 1
$out2 = Join-Path $tmp "wf_cache2.html"; $hdr2 = Join-Path $tmp "wf_cache2.hdr"
curl.exe -s -o $out2 -D $hdr2 ($base + "/Cache.aspx") | Out-Null
$htmlC2 = Get-Content $out2 -Raw
Check "second request served from cache" ([bool](Select-String -Path $hdr2 -Pattern "X-WebForms-Cache: hit"))
$t1 = [regex]::Match($htmlC1, 'Page rendered at:.*?>([^<]+)<').Groups[1].Value
$t2 = [regex]::Match($htmlC2, 'Page rendered at:.*?>([^<]+)<').Groups[1].Value
Check "cached page body frozen" ($t1 -and ($t1 -eq $t2))
$f1 = [regex]::Match($htmlC1, '(\d\d:\d\d:\d\d\.\d+)').Groups[1].Value
$f2 = [regex]::Match($htmlC2, '(\d\d:\d\d:\d\d\.\d+)').Groups[1].Value
Check "Substitution stays fresh" ($f1 -and $f2 -and ($f1 -ne $f2))

Write-Output "== Theme page (/Theme.aspx) =="
$r23 = Get-Html "/Theme.aspx"
Check "HTTP 200" ($r23.Code -eq "200")
Check "skins override markup colors" ($r23.Html -match "#000080" -and $r23.Html -match "This label is themed navy")

Write-Output "== GET /Register.aspx (CreateUserWizard) =="
$r24 = Get-Html "/Register.aspx"
Check "HTTP 200" ($r24.Code -eq "200")
Check "create-user wizard rendered" ($r24.Html -match "Confirm password" -and $r24.Html -match "Create User")

Write-Output "== GET / (default document) =="
$r9 = Get-Html "/"
Check "Default.aspx served at /" ($r9.Code -eq "200" -and $r9.Html -match "Greet")

Write-Output ""
if ($failures -eq 0) { Write-Output "ALL HTTP TESTS PASSED" } else { Write-Output "$failures FAILURES" }
exit $failures
