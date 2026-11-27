param(
    [string]$Label = '',
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [string]$Output = ''
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $taskRoot
try {
    $lock = Get-Content -Raw -Encoding UTF8 'docs/environment-lock.json' | ConvertFrom-Json
    $env:DOTNET_ROOT = Split-Path -Parent $lock.sdk.path
    $env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
    $env:DOTNET_CLI_HOME = Join-Path $taskRoot '.tools/dotnet-home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    $env:NUGET_PACKAGES = Join-Path $taskRoot '.tools/nuget-packages'
    $env:NUGET_HTTP_CACHE_PATH = Join-Path $taskRoot '.tools/nuget-http-cache'

    & $lock.sdk.path build tests/Tube.Benchmark/Tube.Benchmark.csproj --configuration $Configuration -m:2 -nodeReuse:false -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $benchExe = Join-Path $taskRoot ("tests/Tube.Benchmark/bin/$Configuration/net10.0-windows/win-x64/Tube.Benchmark.exe")
    if (-not [string]::IsNullOrWhiteSpace($Output)) {
        $outJson = if ([IO.Path]::IsPathRooted($Output)) { [IO.Path]::GetFullPath($Output) } else { [IO.Path]::GetFullPath((Join-Path $taskRoot $Output)) }
        if ([string]::IsNullOrWhiteSpace($Label)) {
            $Label = [IO.Path]::GetFileNameWithoutExtension($outJson)
        }
    } else {
        if ([string]::IsNullOrWhiteSpace($Label)) {
            $Label = 'run'
        }
        $outJson = Join-Path $taskRoot ("debug_output/benchmarks/$Label.json")
    }
    & $benchExe --mode full --label $Label --out $outJson
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Saved benchmark report: $outJson"
}
finally {
    Pop-Location
}
