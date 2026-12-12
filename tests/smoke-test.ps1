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

$vs = [regex]::Match($r.Html, 'name="__VIEWSTATE"[^>]*value="([^"]*)"').Groups[1].Value

Write-Output "== POST /Default.aspx (Greet button) =="
$dec = [System.Net.WebUtility]::HtmlDecode($r.Html)
$greetTarget = [regex]::Match($dec, "__doPostBack\('([^']*GreetButton)',''\)").Groups[1].Value
$nameField = [regex]::Match($r.Html, 'name="([^"]*NameBox)"').Groups[1].Value
Check "names extracted from HTML" ($greetTarget -and $nameField)
$r2 = Post-Html "/Default.aspx" @{
    "__VIEWSTATE"   = $vs
    "__EVENTTARGET" = $greetTarget
    "__EVENTARGUMENT" = ""
    $nameField = "Mundo"
}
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
$r4 = Post-Html "/Data.aspx" @{
    "__VIEWSTATE" = $vs3
    "__EVENTTARGET" = $target
    "__EVENTARGUMENT" = ""
}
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
$r6 = Post-Html "/Valid.aspx" @{
    "__VIEWSTATE" = $vs5
    "__EVENTTARGET" = $submitTarget
    "__EVENTARGUMENT" = ""
    $emailField = ""
    $ageField = ""
}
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
$r8 = Post-Html "/About.aspx" @{
    "__VIEWSTATE" = $vs7
    "__EVENTTARGET" = $aboutTarget
    "__EVENTARGUMENT" = ""
}
$d8 = [System.Net.WebUtility]::HtmlDecode($r8.Html)
Check "master cast + Web.config" ($d8 -match "SiteName: WebForms Sample" -and $d8 -match "available")

Write-Output "== GET / (default document) =="
$r9 = Get-Html "/"
Check "Default.aspx served at /" ($r9.Code -eq "200" -and $r9.Html -match "Greet")

Write-Output ""
if ($failures -eq 0) { Write-Output "ALL HTTP TESTS PASSED" } else { Write-Output "$failures FAILURES" }
exit $failures
