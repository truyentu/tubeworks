param([ValidateSet('Debug','Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $taskRoot
try {
    $lock = Get-Content -Raw -Encoding UTF8 docs/environment-lock.json | ConvertFrom-Json
    if ($lock.schemaVersion -ne 1 -or $lock.stage -notin @('ManagedSdkReady','ToolchainReady','NativeAudited','GateAReady')) { throw 'Toolchain lock not ready.' }
    if (-not $lock.compatibility.developmentOsVerified -or -not $lock.compatibility.workerRuntimeVerified) { throw 'Compatibility evidence missing.' }
    if (-not (Test-Path -LiteralPath $lock.sdk.path -PathType Leaf)) { throw 'SDK not found.' }
    $env:DOTNET_ROOT = Split-Path -Parent $lock.sdk.path
    $env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
    $env:DOTNET_CLI_HOME = Join-Path $taskRoot '.tools/dotnet-home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    $env:NUGET_PACKAGES = Join-Path $taskRoot '.tools/nuget-packages'
    $env:NUGET_HTTP_CACHE_PATH = Join-Path $taskRoot '.tools/nuget-http-cache'
    $activeSdk = (& $lock.sdk.path --version)
    if ($LASTEXITCODE -ne 0 -or $activeSdk.Trim() -ne $lock.sdk.version) { throw 'SDK pin mismatch.' }
    & $lock.sdk.path build TubeWorks.sln --configuration $Configuration -m:2 -nodeReuse:false -p:UseSharedCompilation=false
    $buildExit = $LASTEXITCODE
    if ($buildExit -ne 0) { exit $buildExit }
    foreach ($clientArchitecture in @('x86','x64')) {
        $hostStubOutput = Join-Path $taskRoot ('artifacts/verification/hoststub-net481-' + $clientArchitecture + '/' + $Configuration + '/')
        & $lock.sdk.path build tests/Tube.HostStub/Tube.HostStub.csproj --framework net481 --configuration $Configuration --no-restore -m:2 -nodeReuse:false -p:UseSharedCompilation=false '-p:RuntimeIdentifier=' ('-p:PlatformTarget=' + $clientArchitecture) ('-p:OutputPath=' + $hostStubOutput)
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

        $clientOutput = Join-Path $taskRoot ('artifacts/verification/net481-' + $clientArchitecture + '/' + $Configuration + '/')
        & $lock.sdk.path build tests/Tube.ClientChecks/Tube.ClientChecks.csproj --framework net481 --configuration $Configuration --no-restore -m:2 -nodeReuse:false -p:UseSharedCompilation=false '-p:RuntimeIdentifier=' ('-p:PlatformTarget=' + $clientArchitecture) ('-p:OutputPath=' + $clientOutput)
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
} finally { Pop-Location }
