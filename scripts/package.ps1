# Builds dist\InstagramDesktop-Setup.exe: the app with .NET, the Windows App SDK and Python inside.
# It only uses what Windows and this project already have. Safe to run again.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$dist = Join-Path $root 'dist'
$app = Join-Path $dist 'app'
$source = Join-Path $root 'integration\instagram_service'
$service = Join-Path $app 'integration\instagram_service'
$python = Join-Path $service 'python'
$venv = Join-Path $source '.venv\Scripts\python.exe'
$dotnet = Join-Path $root '.dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
if (-not (Test-Path $venv)) { throw 'Run scripts\setup.ps1 first.' }

function Invoke-Checked([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program failed with code $LASTEXITCODE" }
}

function Copy-Tree([string]$From, [string]$To, [string[]]$Without) {
    # robocopy uses the codes below 8 for success.
    & robocopy.exe $From $To /E /NFL /NDL /NJH /NJS /NP /XD $Without /XF *.pyc _test*.pyd tcl*.dll tk*.dll _tkinter.pyd | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying $From failed with code $LASTEXITCODE" }
}

if (Test-Path $app) { Remove-Item -Recurse -Force $app }

Write-Host 'Building the app'
Invoke-Checked $dotnet @(
    'publish', (Join-Path $root 'src\InstagramDesktop.App\InstagramDesktop.App.csproj'), '-c', 'Release', '-o', $app, '--nologo', '-v', 'quiet',
    '--self-contained', 'true', '-p:WindowsAppSDKSelfContained=true', '-p:PublishReadyToRun=true', '-p:DebugType=none')

Write-Host 'Adding Python and the service'
$base = (& $venv -c 'import sys; print(sys.base_prefix)').Trim()
$name = (& $venv -c "import sys; print('python%d%d' % sys.version_info[:2])").Trim()
New-Item -ItemType Directory -Force $python | Out-Null
foreach ($file in 'python.exe', 'python3.dll', "$name.dll", 'vcruntime140.dll', 'vcruntime140_1.dll', 'LICENSE.txt') {
    Copy-Item (Join-Path $base $file) $python
}
Copy-Tree (Join-Path $base 'DLLs') (Join-Path $python 'DLLs') @('__pycache__')
Copy-Tree (Join-Path $base 'Lib') (Join-Path $python 'Lib') @('__pycache__', 'test', 'idlelib', 'tkinter', 'turtledemo', 'ensurepip', 'site-packages')
Copy-Tree (Join-Path $source 'app') (Join-Path $service 'app') @('__pycache__')
Invoke-Checked $venv @(
    '-m', 'pip', 'install', '--quiet', '--disable-pip-version-check', '--no-compile',
    '--target', (Join-Path $python 'Lib\site-packages'), '-r', (Join-Path $source 'requirements.txt'))

# With this file, Python ignores every other Python on the PC. The last line leads to the service.
Set-Content -Encoding Ascii (Join-Path $python "$name._pth") 'DLLs', 'Lib', 'Lib\site-packages', '..'

Write-Host 'Packing'
Copy-Item (Join-Path $PSScriptRoot 'installer\uninstall.ps1') $app
$pack = Join-Path $dist 'pack'
if (Test-Path $pack) { Remove-Item -Recurse -Force $pack }
New-Item -ItemType Directory $pack | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'installer\install.ps1') $pack
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($app, (Join-Path $pack 'app.zip'))

$setup = Join-Path $dist 'InstagramDesktop-Setup.exe'
if (Test-Path $setup) { Remove-Item -Force $setup }
$directions = Join-Path $pack 'setup.sed'
@"
[Version]
Class=IEXPRESS
SEDVersion=3
[Options]
PackagePurpose=InstallApp
ShowInstallProgramWindow=1
HideExtractAnimation=0
UseLongFileName=1
InsideCompressed=0
CAB_FixedSize=0
CAB_ResvCodeSigning=0
RebootMode=N
InstallPrompt=
DisplayLicense=
FinishMessage=
TargetName=$setup
FriendlyName=Instagram Desktop
AppLaunched=powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File install.ps1
PostInstallCmd=<None>
AdminQuietInstCmd=
UserQuietInstCmd=
SourceFiles=SourceFiles
[SourceFiles]
SourceFiles0=$pack
[SourceFiles0]
install.ps1=
app.zip=
"@ | Set-Content -Encoding Ascii $directions
Start-Process -Wait iexpress.exe -ArgumentList '/N', '/Q', $directions
if (-not (Test-Path $setup)) { throw 'IExpress did not make the setup file.' }
Remove-Item -Recurse -Force $pack
Write-Host ('{0} ({1:N0} MB)' -f $setup, ((Get-Item $setup).Length / 1MB))
