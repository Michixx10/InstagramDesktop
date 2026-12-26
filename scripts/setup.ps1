# Creates the Python environment for the integration service. Safe to run again.
$ErrorActionPreference = 'Stop'
$service = Join-Path $PSScriptRoot '..\integration\instagram_service'
$python = Join-Path $service '.venv\Scripts\python.exe'

if (-not (Test-Path $python)) { py -3 -m venv (Join-Path $service '.venv') }
& $python -m pip install --disable-pip-version-check -r (Join-Path $service 'requirements-dev.txt')
if ($LASTEXITCODE -ne 0) { throw 'pip install failed' }
