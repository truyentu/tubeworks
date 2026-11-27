param(
    [ValidateSet('Runner','GateA','Policy','Math','Support','Carrier','Scope','Datum','Comparator','Partition','Unbend','Join','Validation','P12','Preview','RoundTrip','Wpf','Recovery','All')]
    [string]$Suite = 'Runner',
    [string]$Case,
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$lock = Get-Content -Raw -Encoding UTF8 (Join-Path $taskRoot 'docs/environment-lock.json') | ConvertFrom-Json
$env:DOTNET_ROOT = Split-Path -Parent $lock.sdk.path
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:DOTNET_CLI_HOME = Join-Path $taskRoot '.tools/dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:TUBEWORKS_CONFIGURATION = $Configuration
if ($Case -and ($Suite -eq 'All' -or $Case -notmatch ('^' + [regex]::Escape($Suite) + '\.[A-Za-z0-9]+$'))) { Write-Error 'Invalid case filter for selected suite.' -ErrorAction Continue; exit 2 }
$runName = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfff') + '-' + [Guid]::NewGuid().ToString('N')
$reportDirectory = Join-Path $taskRoot ('debug_output/checks/' + $runName)
[IO.Directory]::CreateDirectory($reportDirectory) | Out-Null
$results = New-Object 'System.Collections.Generic.List[object]'
$script:failed = $false
$script:incomplete = $false

function Invoke-Check([string]$label, [string]$executable, [string]$testSuite, [string]$filter) {
    $reportPath = Join-Path $reportDirectory ($label + '.json')
    if (-not (Test-Path -LiteralPath $executable -PathType Leaf)) {
        $results.Add(@{label=$label;status='NotRun';reason='Build executable first';executable=$executable})
        $script:incomplete=$true
        return
    }
    $testArguments = @('--suite',$testSuite,'--report',$reportPath)
    if ($filter) { $testArguments += @('--case',$filter) }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $executable @testArguments > (Join-Path $reportDirectory ($label + '.stdout.log')) 2>&1
        $testExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    if (-not (Test-Path -LiteralPath $reportPath)) { $script:failed=$true; $results.Add(@{label=$label;status='Failed';exit=$testExit;reason='No test report'}); return }
    $data = Get-Content -Raw -Encoding UTF8 -LiteralPath $reportPath | ConvertFrom-Json
    $caseCount = @($data.Cases).Count
    $failures = @($data.Cases | Where-Object { -not $_.Passed }).Count
    $verdict = 'Passed'
    if ($testExit -ne 0 -or $caseCount -eq 0 -or $failures -ne 0) { $script:failed=$true; $verdict='Failed' }
    $results.Add(@{label=$label;status=$verdict;exit=$testExit;cases=$caseCount;failures=$failures;report=$reportPath})
    Write-Host ($label + ': ' + $verdict + ', cases=' + $caseCount + ', failures=' + $failures)
    if ($verdict -eq 'Failed') { foreach ($item in $data.Cases | Where-Object { -not $_.Passed }) { Write-Host ($item.Name + ': ' + $item.Detail) }; if ($data.Error) { Write-Host $data.Error } }
}

$runner = Join-Path $taskRoot ('tests/Tube.RunnerChecks/bin/' + $Configuration + '/net10.0-windows/win-x64/Tube.RunnerChecks.exe')
$kernel = Join-Path $taskRoot ('tests/Tube.Checks/bin/' + $Configuration + '/net10.0-windows/win-x64/Tube.Checks.exe')
$managedClient = Join-Path $taskRoot ('tests/Tube.ClientChecks/bin/' + $Configuration + '/net10.0-windows/Tube.ClientChecks.exe')
$suites = @($Suite)
if ($Suite -eq 'All') { $suites = @('Runner','GateA','Policy','Math','Support','Carrier','Scope','Datum','Comparator','Partition','Unbend','Join','Validation','P12','Preview','RoundTrip','Wpf','Recovery') }
foreach ($selected in $suites) {
    if ($selected -eq 'Runner') { Invoke-Check 'Runner' $runner 'Runner' $Case; continue }
    if ($selected -in @('Policy','Math','Support','Carrier','Scope','Datum','Comparator','Partition','Unbend','Join','Validation','P12','Preview','RoundTrip','Recovery')) {
        if (-not $Case -or ($Case -notlike 'Join.Client*' -and $Case -notlike 'RoundTrip.Client*' -and $Case -notlike 'Recovery.Client*')) { Invoke-Check $selected $kernel $selected $Case }
        if ($selected -eq 'Join' -and (-not $Case -or $Case -like 'Join.Client*')) {
            Invoke-Check 'Join-Client-net10' $managedClient 'Join' $Case
            foreach ($architecture in @('x86','x64')) {
                $joinClient = Join-Path $taskRoot ('artifacts/verification/net481-' + $architecture + '/' + $Configuration + '/Tube.ClientChecks.exe')
                Invoke-Check ('Join-Client-net481-' + $architecture) $joinClient 'Join' $Case
            }
        }
        if ($selected -eq 'RoundTrip' -and (-not $Case -or $Case -like 'RoundTrip.Client*')) {
            Invoke-Check 'RoundTrip-Client-net10' $managedClient 'RoundTrip' $Case
            foreach ($architecture in @('x86','x64')) {
                $rtClient = Join-Path $taskRoot ('artifacts/verification/net481-' + $architecture + '/' + $Configuration + '/Tube.ClientChecks.exe')
                Invoke-Check ('RoundTrip-Client-net481-' + $architecture) $rtClient 'RoundTrip' $Case
            }
        }
        if ($selected -eq 'Recovery' -and (-not $Case -or $Case -like 'Recovery.Client*')) {
            Invoke-Check 'Recovery-Client-net10' $managedClient 'Recovery' $Case
            foreach ($architecture in @('x86','x64')) {
                $recClient = Join-Path $taskRoot ('artifacts/verification/net481-' + $architecture + '/' + $Configuration + '/Tube.ClientChecks.exe')
                Invoke-Check ('Recovery-Client-net481-' + $architecture) $recClient 'Recovery' $Case
            }
        }
        continue
    }
    if ($selected -eq 'Wpf') {
        Invoke-Check 'Wpf-net10' $managedClient 'Wpf' $Case
        foreach ($architecture in @('x86','x64')) {
            $wpfClient = Join-Path $taskRoot ('artifacts/verification/net481-' + $architecture + '/' + $Configuration + '/Tube.ClientChecks.exe')
            Invoke-Check ('Wpf-net481-' + $architecture) $wpfClient 'Wpf' $Case
        }
        continue
    }
    if ($selected -ne 'GateA') { $results.Add(@{label=$selected;status='NotRun';reason='Execution slice not opened'}); $script:incomplete=$true; continue }
    if ($Case) {
        if ($Case.StartsWith('GateA.Client', [StringComparison]::Ordinal)) { Invoke-Check 'Client-net10-filtered' $managedClient 'GateA' $Case }
        else { Invoke-Check 'Kernel-filtered' $kernel 'GateA' $Case }
        continue
    }
    Invoke-Check 'Kernel' $kernel 'GateA' $null
    Invoke-Check 'Client-net10' $managedClient 'GateA' $null
    $frameworkRelease = (Get-ItemProperty -LiteralPath 'HKLM:/SOFTWARE/Microsoft/NET Framework Setup/NDP/v4/Full' -ErrorAction SilentlyContinue).Release
    $frameworkReady = $frameworkRelease -ge 533320
    if ($frameworkReady) {
        foreach ($architecture in @('x86','x64')) {
            $frameworkClient = Join-Path $taskRoot ('artifacts/verification/net481-' + $architecture + '/' + $Configuration + '/Tube.ClientChecks.exe')
            Invoke-Check ('Client-net481-' + $architecture) $frameworkClient 'GateA' $null
        }
    } else { $results.Add(@{label='Client-net481-runtime';status='NotRun';reason='Framework4.8.1 runtime not active; installer restart pending';release=$frameworkRelease}); $script:incomplete=$true }
    $acceptance = Get-Content -Raw -Encoding UTF8 (Join-Path $taskRoot 'docs/gate-a-acceptance.json') | ConvertFrom-Json
    foreach ($pending in $acceptance.remaining) {
        if ($pending.id -eq 'Net481RuntimeMatrix' -and $frameworkReady) { continue }
        $results.Add(@{label=('GateA.' + $pending.id);status=$pending.status;reason=$pending.reason}); $script:incomplete=$true
    }
}
$summary = @{schemaVersion=1;suite=$Suite;case=$Case;configuration=$Configuration;complete=(-not $script:incomplete -and -not $script:failed);results=$results.ToArray()}
$summary | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $reportDirectory 'summary.json')
Write-Host ('Report: ' + (Join-Path $reportDirectory 'summary.json'))
if ($script:failed) { exit 1 }
if ($script:incomplete) { Write-Host 'Incomplete: required acceptance checks remain Blocked/NotRun. Passing subset cases do not mean a full gate pass.'; exit 2 }
exit 0
