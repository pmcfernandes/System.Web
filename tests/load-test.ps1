param(
    [string]$BaseUrl = "http://localhost:5177",
    [string]$Path = "/Default.aspx",
    [int]$Requests = 200
)

# Simple load test against a running WebForms site: measures the cold request
# (runtime compilation) and warm throughput/latency.
Add-Type -AssemblyName System.Net.Http
$client = New-Object System.Net.Http.HttpClient
$client.Timeout = [TimeSpan]::FromSeconds(30)
$url = $BaseUrl.TrimEnd('/') + $Path

Write-Output "Load testing $url ($Requests warm requests)..."

$cold = [System.Diagnostics.Stopwatch]::StartNew()
$null = $client.GetStringAsync($url).Result
$cold.Stop()

$times = New-Object System.Collections.Generic.List[double]
$total = [System.Diagnostics.Stopwatch]::StartNew()
for ($i = 0; $i -lt $Requests; $i++) {
    $one = [System.Diagnostics.Stopwatch]::StartNew()
    $null = $client.GetStringAsync($url).Result
    $one.Stop()
    $times.Add($one.Elapsed.TotalMilliseconds)
}
$total.Stop()

$sorted = @($times | Sort-Object)
$avg = ($times | Measure-Object -Average).Average
$p50 = $sorted[[int]($sorted.Count * 0.50)]
$p95 = $sorted[[int]($sorted.Count * 0.95)]

Write-Output ("cold request (first, incl. compilation): {0:N0} ms" -f $cold.Elapsed.TotalMilliseconds)
Write-Output ("warm: {0} requests in {1:N1}s -> {2:N1} req/s" -f $Requests, $total.Elapsed.TotalSeconds, ($Requests / $total.Elapsed.TotalSeconds))
Write-Output ("latency (ms): avg {0:N1} | p50 {1:N1} | p95 {2:N1} | max {3:N1}" -f $avg, $p50, $p95, $sorted[-1])
