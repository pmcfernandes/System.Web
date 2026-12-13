# Runs the test suite with code coverage (coverlet) and prints a summary.
# Usage: pwsh tests/coverage.ps1
$root = Split-Path -Parent $PSScriptRoot
$reports = Join-Path $root "tests\TestResults"

if (Test-Path $reports) { Remove-Item $reports -Recurse -Force }

dotnet test (Join-Path $root "tests\WebForms.Core.Tests") --collect:"XPlat Code Coverage" --results-directory $reports

$cobertura = Get-ChildItem -Path $reports -Filter "coverage.cobertura.xml" -Recurse | Select-Object -First 1
if (-not $cobertura) {
    Write-Output "No coverage report found."
    exit 1
}

[xml]$doc = Get-Content $cobertura.FullName
$lineRate = [double]$doc.coverage.'line-rate' * 100
$branchRate = [double]$doc.coverage.'branch-rate' * 100

Write-Output ""
Write-Output ("Coverage report: " + $cobertura.FullName)
Write-Output ("line coverage:   {0:N1}%" -f $lineRate)
Write-Output ("branch coverage: {0:N1}%" -f $branchRate)
