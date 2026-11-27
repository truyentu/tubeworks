param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

function Get-PeMachine([string]$filePath) {
    $bytes = [IO.File]::ReadAllBytes($filePath)
    if ($bytes.Length -lt 128 -or $bytes[0] -ne 0x4D -or $bytes[1] -ne 0x5A) {
        throw "Not a valid PE binary: $filePath"
    }
    $peOffset = [BitConverter]::ToInt32($bytes, 0x3C)
    if ($bytes[$peOffset] -ne 0x50 -or $bytes[$peOffset + 1] -ne 0x45) {
        throw "Invalid PE signature: $filePath"
    }
    return [BitConverter]::ToUInt16($bytes, $peOffset + 4)
}

function Get-FileSha256Lower([string]$filePath) {
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $filePath).Hash.ToLowerInvariant()
}

function Copy-DirectoryAdditive([string]$sourceDir, [string]$destDir) {
    [IO.Directory]::CreateDirectory($destDir) | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $sourceDir -Force) {
        $target = Join-Path $destDir $item.Name
        if ($item.PSIsContainer) {
            Copy-DirectoryAdditive $item.FullName $target
        } else {
            Copy-Item -LiteralPath $item.FullName -Destination $target -Force
        }
    }
}

function Stage-PortableDotnetRuntime([string]$dotnetSource, [string]$dotnetDest) {
    [IO.Directory]::CreateDirectory($dotnetDest) | Out-Null
    foreach ($rootFile in @('dotnet.exe','LICENSE.TXT','ThirdPartyNotices.txt')) {
        $src = Join-Path $dotnetSource $rootFile
        if (Test-Path -LiteralPath $src -PathType Leaf) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $dotnetDest $rootFile) -Force
        }
    }
    Copy-DirectoryAdditive (Join-Path $dotnetSource 'host') (Join-Path $dotnetDest 'host')
    foreach ($fx in @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App')) {
        $fxSrc = Join-Path $dotnetSource (Join-Path 'shared' $fx)
        $fxDst = Join-Path $dotnetDest (Join-Path 'shared' $fx)
        Copy-DirectoryAdditive $fxSrc $fxDst
    }
}

function Assert-NoNativeCadInManagedDir([string]$managedDir) {
    $forbidden = Get-ChildItem -LiteralPath $managedDir -File | Where-Object {
        $_.Name -like 'TK*.dll' -or
        $_.Name -like 'Macad.*.dll' -or
        $_.Name -like 'tbb*.dll' -or
        $_.Name -in @('freetype.dll','Ijwhost.dll','Tube.Cad.dll','Tube.Worker.exe')
    }
    if (@($forbidden).Count -gt 0) {
        $names = ($forbidden | Select-Object -ExpandProperty Name) -join ', '
        throw "Native/worker isolation violated in $managedDir : $names"
    }
}

function Verify-WorkerNativeManifest([string]$workerDir) {
    $manifestPath = Join-Path $workerDir 'native-dependencies.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        throw "Missing native-dependencies.json in $workerDir"
    }
    $entries = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestPath | ConvertFrom-Json
    foreach ($entry in $entries) {
        $filePath = Join-Path $workerDir $entry.file
        if (-not (Test-Path -LiteralPath $filePath -PathType Leaf)) {
            throw "Missing required native/bridge dependency in worker bundle: $($entry.file)"
        }
        $info = Get-Item -LiteralPath $filePath
        if ($info.Length -ne [int64]$entry.bytes) {
            throw "Byte size mismatch for $($entry.file): expected $($entry.bytes), got $($info.Length)"
        }
        $actualHash = Get-FileSha256Lower $filePath
        if ($actualHash -ne $entry.sha256.ToLowerInvariant()) {
            throw "SHA-256 mismatch for $($entry.file): expected $($entry.sha256), got $actualHash"
        }
        $machine = Get-PeMachine $filePath
        if ($machine -ne 0x8664) {
            throw ("Non-x64 native/bridge PE in worker bundle: {0} (0x{1:x4})" -f $entry.file, $machine)
        }
    }
    return @($entries).Count
}

Push-Location -LiteralPath $taskRoot
try {
    $lock = Get-Content -Raw -Encoding UTF8 'docs/environment-lock.json' | ConvertFrom-Json
    $dotnetRoot = Split-Path -Parent $lock.sdk.path

    $workerBuildDir = Join-Path $taskRoot ("src/Tube.Worker/bin/$Configuration/net10.0-windows/win-x64")
    $standaloneX64Dir = Join-Path $taskRoot ("artifacts/verification/net481-x64/$Configuration")
    $hostStubX86Dir = Join-Path $taskRoot ("artifacts/verification/hoststub-net481-x86/$Configuration")
    $hostStubX64Dir = Join-Path $taskRoot ("artifacts/verification/hoststub-net481-x64/$Configuration")

    foreach ($requiredDir in @($workerBuildDir, $standaloneX64Dir, $hostStubX86Dir, $hostStubX64Dir)) {
        if (-not (Test-Path -LiteralPath $requiredDir -PathType Container)) {
            throw "Build outputs missing ($requiredDir). Run scripts/Build.ps1 -Configuration $Configuration first."
        }
    }

    $releaseRoot = Join-Path $taskRoot 'artifacts/release'
    $standaloneBundle = Join-Path $releaseRoot 'Standalone-net481-x64'
    $sdkBundle = Join-Path $releaseRoot 'ControllerSdk-net481'

    [IO.Directory]::CreateDirectory($standaloneBundle) | Out-Null
    [IO.Directory]::CreateDirectory($sdkBundle) | Out-Null

    # 1. Stage Standalone-net481-x64 root (pure .NET Framework 4.8.1 managed files only)
    $standaloneFiles = @(
        'Tube.Standalone.exe',
        'Tube.Standalone.exe.config',
        'Tube.Wpf.dll',
        'Tube.Client.dll',
        'Tube.Transport.dll',
        'Tube.Contracts.dll'
    )
    foreach ($f in $standaloneFiles) {
        $src = Join-Path $standaloneX64Dir $f
        if (Test-Path -LiteralPath $src -PathType Leaf) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $standaloneBundle $f) -Force
        } elseif ($f -notlike '*.config') {
            throw "Required standalone file missing: $src"
        }
    }

    Copy-DirectoryAdditive $workerBuildDir (Join-Path $standaloneBundle 'worker')
    Stage-PortableDotnetRuntime $dotnetRoot (Join-Path $standaloneBundle 'dotnet')

    foreach ($docPair in @(
        @{Src='docs/third-party-notices.md'; Dst='THIRD-PARTY-NOTICES.md'},
        @{Src='docs/integration-guide.md'; Dst='INTEGRATION-GUIDE.md'},
        @{Src='docs/release-checklist.md'; Dst='RELEASE-CHECKLIST.md'}
    )) {
        $docSrc = Join-Path $taskRoot $docPair.Src
        if (Test-Path -LiteralPath $docSrc -PathType Leaf) {
            Copy-Item -LiteralPath $docSrc -Destination (Join-Path $standaloneBundle $docPair.Dst) -Force
        }
    }

    # 2. Stage ControllerSdk-net481 (shared WPF/IPC libraries + x86 & x64 HostStub samples + isolated worker)
    $sdkLibDir = Join-Path $sdkBundle 'lib/net481'
    [IO.Directory]::CreateDirectory($sdkLibDir) | Out-Null
    foreach ($dll in @('Tube.Contracts.dll','Tube.Transport.dll','Tube.Client.dll','Tube.Wpf.dll')) {
        Copy-Item -LiteralPath (Join-Path $hostStubX64Dir $dll) -Destination (Join-Path $sdkLibDir $dll) -Force
    }

    $sdkSampleX86 = Join-Path $sdkBundle 'host-samples/net481-x86'
    $sdkSampleX64 = Join-Path $sdkBundle 'host-samples/net481-x64'
    Copy-DirectoryAdditive $hostStubX86Dir $sdkSampleX86
    Copy-DirectoryAdditive $hostStubX64Dir $sdkSampleX64
    Copy-DirectoryAdditive $workerBuildDir (Join-Path $sdkBundle 'worker')
    Stage-PortableDotnetRuntime $dotnetRoot (Join-Path $sdkBundle 'dotnet')

    $sdkDocsDir = Join-Path $sdkBundle 'docs'
    [IO.Directory]::CreateDirectory($sdkDocsDir) | Out-Null
    foreach ($docFile in @('integration-guide.md','third-party-notices.md','release-checklist.md')) {
        $srcDoc = Join-Path $taskRoot (Join-Path 'docs' $docFile)
        if (Test-Path -LiteralPath $srcDoc -PathType Leaf) {
            Copy-Item -LiteralPath $srcDoc -Destination (Join-Path $sdkDocsDir $docFile) -Force
        }
    }

    # 3. Verify strict process & native binary isolation, PE architectures, and SHA-256 lock
    Assert-NoNativeCadInManagedDir $standaloneBundle
    Assert-NoNativeCadInManagedDir $sdkLibDir
    Assert-NoNativeCadInManagedDir $sdkSampleX86
    Assert-NoNativeCadInManagedDir $sdkSampleX64

    $verifiedStandaloneNative = Verify-WorkerNativeManifest (Join-Path $standaloneBundle 'worker')
    $verifiedSdkNative = Verify-WorkerNativeManifest (Join-Path $sdkBundle 'worker')

    $standalonePe = Get-PeMachine (Join-Path $standaloneBundle 'Tube.Standalone.exe')
    $hostX86Pe = Get-PeMachine (Join-Path $sdkSampleX86 'Tube.HostStub.exe')
    $hostX64Pe = Get-PeMachine (Join-Path $sdkSampleX64 'Tube.HostStub.exe')
    $workerPe = Get-PeMachine (Join-Path $standaloneBundle 'worker/Tube.Worker.exe')

    if ($standalonePe -ne 0x8664) { throw ("Expected x64 PE (0x8664) for Tube.Standalone.exe, got 0x{0:x4}" -f $standalonePe) }
    if ($hostX86Pe -ne 0x014c) { throw ("Expected x86 PE (0x014c) for net481-x86 Tube.HostStub.exe, got 0x{0:x4}" -f $hostX86Pe) }
    if ($hostX64Pe -ne 0x8664) { throw ("Expected x64 PE (0x8664) for net481-x64 Tube.HostStub.exe, got 0x{0:x4}" -f $hostX64Pe) }
    if ($workerPe -ne 0x8664) { throw ("Expected x64 PE (0x8664) for Tube.Worker.exe, got 0x{0:x4}" -f $workerPe) }

    # 4. Execute live isolated worker --probe using ONLY the staged portable runtime
    $stagedWorkerExe = Join-Path $standaloneBundle 'worker/Tube.Worker.exe'
    $stagedDotnetDir = Join-Path $standaloneBundle 'dotnet'
    $psi = New-Object System.Diagnostics.ProcessStartInfo($stagedWorkerExe, '--probe')
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WorkingDirectory = Split-Path -Parent $stagedWorkerExe
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.EnvironmentVariables['DOTNET_ROOT'] = $stagedDotnetDir
    $psi.EnvironmentVariables['DOTNET_ROOT_X64'] = $stagedDotnetDir
    $psi.EnvironmentVariables['DOTNET_MULTILEVEL_LOOKUP'] = '0'

    $proc = [System.Diagnostics.Process]::Start($psi)
    $probeOut = $proc.StandardOutput.ReadToEnd()
    $probeErr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        throw "Staged worker --probe failed (exit $($proc.ExitCode)): $probeErr"
    }
    $probeCaps = $probeOut.Trim() | ConvertFrom-Json
    if ($probeCaps.ProtocolMajor -ne 1 -or -not $probeCaps.PreviewDatumAvailable -or -not $probeCaps.UnbendExportAvailable) {
        throw "Unexpected staged worker capabilities: $probeOut"
    }

    $manifest = [ordered]@{
        schemaVersion = 1
        generatedAtUtc = [DateTime]::UtcNow.ToString('o')
        configuration = $Configuration
        standaloneBundle = [ordered]@{
            path = $standaloneBundle
            executable = 'Tube.Standalone.exe'
            peMachine = ('0x{0:x4}' -f $standalonePe)
            executableSha256 = (Get-FileSha256Lower (Join-Path $standaloneBundle 'Tube.Standalone.exe'))
            workerPeMachine = ('0x{0:x4}' -f $workerPe)
            workerSha256 = (Get-FileSha256Lower $stagedWorkerExe)
            verifiedNativeDependencies = $verifiedStandaloneNative
            probeCapabilities = $probeCaps
        }
        controllerSdkBundle = [ordered]@{
            path = $sdkBundle
            managedLibraries = @('Tube.Contracts.dll','Tube.Transport.dll','Tube.Client.dll','Tube.Wpf.dll')
            hostSampleX86Pe = ('0x{0:x4}' -f $hostX86Pe)
            hostSampleX64Pe = ('0x{0:x4}' -f $hostX64Pe)
            verifiedNativeDependencies = $verifiedSdkNative
        }
    }

    $manifestOut = Join-Path $releaseRoot 'package-manifest.json'
    $manifest | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 -LiteralPath $manifestOut
    Write-Host "Release bundles staged & verified successfully:"
    Write-Host "  Standalone : $standaloneBundle"
    Write-Host "  SDK Bundle : $sdkBundle"
    Write-Host "  Manifest   : $manifestOut"
    exit 0
}
finally {
    Pop-Location
}
