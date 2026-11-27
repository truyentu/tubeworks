param([ValidateSet('Debug','Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$lock = Get-Content -Raw -Encoding UTF8 (Join-Path $taskRoot 'docs/environment-lock.json') | ConvertFrom-Json
$env:DOTNET_ROOT = Split-Path -Parent $lock.sdk.path
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$worker = Join-Path $taskRoot ('src/Tube.Worker/bin/' + $Configuration + '/net10.0-windows/win-x64/Tube.Worker.exe')
if (-not (Test-Path -LiteralPath $worker -PathType Leaf)) { Write-Error 'Build worker first.' -ErrorAction Continue; exit 2 }
& $worker --probe
exit $LASTEXITCODE
