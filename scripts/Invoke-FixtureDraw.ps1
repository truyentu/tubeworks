param([string]$Script, [string]$Command, [Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$toolRoot = Join-Path $taskRoot 'external/occt791-fixture-tool'
$env:CASROOT = Join-Path $toolRoot 'occt_vc14-64'
$thirdParty = Join-Path $toolRoot '3rdparty-vc14-64'
$binary = Join-Path $env:CASROOT 'win64/vc14/bin/DRAWEXE.exe'
if ((!$Script) -eq (!$Command)) { throw 'Specify exactly one of Script or Command.' }
if ($Script) { $scriptPath = (Resolve-Path -LiteralPath $Script).Path }
$outputPath = [IO.Path]::GetFullPath($OutputDirectory)
if (!$outputPath.StartsWith($taskRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Fixture output must be inside the project workspace.' }
[IO.Directory]::CreateDirectory($outputPath) | Out-Null
# All assignments are process-local. Product Macad dependencies are never on this PATH.
$env:PATH = @((Split-Path $binary), (Join-Path $thirdParty 'tcltk-8.6.15-x64/bin'), (Join-Path $thirdParty 'tbb-2021.13.0-x64/bin'), (Join-Path $thirdParty 'jemalloc-vc14-64/bin'), (Join-Path $thirdParty 'freetype-2.13.3-x64/bin'), (Join-Path $thirdParty 'freeimage-3.18.0-x64/bin'), (Join-Path $thirdParty 'ffmpeg-3.3.4-64/bin'), (Join-Path $thirdParty 'openvr-1.14.15-64/bin/win64'), (Join-Path $thirdParty 'msvc-vc14-64'), (Join-Path $env:SystemRoot 'System32'), $env:SystemRoot) -join ';'
$env:TCL_LIBRARY = Join-Path $thirdParty 'tcltk-8.6.15-x64/lib/tcl8.6'
$env:DRAWHOME = Join-Path $env:CASROOT 'src/DrawResources'
$env:DRAWDEFAULT = Join-Path $env:DRAWHOME 'DrawDefault'
$env:CSF_DrawPluginDefaults = $env:DRAWHOME
$env:CSF_STEPDefaults = Join-Path $env:CASROOT 'src/XSTEPResource'
$env:CSF_XSMessage = Join-Path $env:CASROOT 'src/XSMessage'
$env:CSF_SHMessage = Join-Path $env:CASROOT 'src/SHMessage'
$env:CSF_PluginDefaults = Join-Path $env:CASROOT 'src/StdResource'
$env:CSF_XCAFDefaults = $env:CSF_PluginDefaults
$env:TUBE_FIXTURE_OUTPUT = $outputPath
# Tcl 8.6.15 incorrectly normalizes this machine's Documents folder to an empty
# component. Extended paths avoid that observed Tcl-only normalization defect.
$env:DRAWHOME = ('\\?\' + $env:DRAWHOME).Replace('\','/')
$env:DRAWDEFAULT = ('\\?\' + $env:DRAWDEFAULT).Replace('\','/')
if ($Script) { $scriptPath = ('\\?\' + $scriptPath).Replace('\','/') }
Push-Location -LiteralPath $outputPath
try {
    if ($Script) { & $binary '-b' '-f' $scriptPath }
    else { & $binary '-b' '-c' $Command }
    $toolExit = $LASTEXITCODE
} finally { Pop-Location }
exit $toolExit
