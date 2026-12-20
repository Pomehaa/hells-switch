# Run locally with a fresh, isolated test directory. No real sign-in is required.
[CmdletBinding()]
param([switch]$Full)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ('hells-switch-checks-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($root)
$previousTemp = $env:TEMP
$previousTmp = $env:TMP
$checks = @('Tests','LanguageChecks','DirectoryChecks','FlowChecks','HealthChecks','DashboardChecks','SwitchChecks')
if ($Full) { $checks += 'CharacterChecks' }
$total = 0
try {
    $env:TEMP = $root
    $env:TMP = $root
    Write-Output "Tests and logs: $root"
    foreach ($suite in $checks) {
        $path = Join-Path $root $suite
        [void][IO.Directory]::CreateDirectory($path)
        $build = @{}
        $build[$suite] = $true
        & (Join-Path $PSScriptRoot 'build.ps1') @build
        $parameters = @()
        if ($suite -in 'Tests','HealthChecks','CharacterChecks') { $parameters = @($path) }
        $log = Join-Path $root ($suite + '.log')
        & (Join-Path $root ('Orbit.' + $suite + '.exe')) @parameters | Out-File -LiteralPath $log -Encoding UTF8
        $exitCode = $LASTEXITCODE
        $lines = Get-Content -LiteralPath $log -Encoding UTF8
        $count = @($lines | Where-Object { $_ -match '^OK ' }).Count
        if ($exitCode -ne 0 -or $count -eq 0 -or $lines -match '^FAIL ') {
            $lines | Select-Object -Last 10
            throw "Check failed: $suite, exit $exitCode. See $log"
        }
        Write-Output "$suite passed ($count)"
        $total += $count
    }
    Write-Output "Passed $total checks"
} finally {
    $env:TEMP = $previousTemp
    $env:TMP = $previousTmp
}
