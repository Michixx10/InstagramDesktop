# Removes Instagram Desktop. Windows Settings runs this from the installed folder.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$name = 'Instagram Desktop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\InstagramDesktop'
$data = Join-Path $env:LOCALAPPDATA 'InstagramDesktop'
$exe = Join-Path $target 'InstagramDesktop.App.exe'

# This script has no window of its own, so without an owner the question could open behind Settings.
$front = New-Object Windows.Forms.Form -Property @{ TopMost = $true }
$answer = [Windows.Forms.MessageBox]::Show(
    $front,
    "Remove $name from this PC?`n`nYes: also remove your login, settings and saved drafts from this PC.`nNo: keep them for a later install.`nCancel: remove nothing.`n`nYour Instagram account does not change.",
    $name, 'YesNoCancel', 'Question', 'Button2')
if ($answer -eq 'Cancel') { exit 0 }

try {
    foreach ($process in @(Get-Process InstagramDesktop.App -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })) {
        # Without its window it goes on by the clock, so it has a signal of its own to end.
        $quit = $null
        if ([Threading.EventWaitHandle]::TryOpenExisting("InstagramDesktop.Quit.$($process.Id)", [ref]$quit)) { [void]$quit.Set() }
        else { [void]$process.CloseMainWindow() }
        if (-not $process.WaitForExit(10000)) { throw "$name is still open. Close it and try again." }
    }

    # The browser and Python stop shortly after the app.
    Start-Sleep -Seconds 3
    Set-Location $env:TEMP
    foreach ($folder in $target, "$target.old", "$target.new") { if (Test-Path $folder) { Remove-Item -Recurse -Force $folder } }
    if ($answer -eq 'Yes' -and (Test-Path $data)) { Remove-Item -Recurse -Force $data }
    Remove-Item -Force (Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk") -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\InstagramDesktop' -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name InstagramDesktop -ErrorAction SilentlyContinue
    [Windows.Forms.MessageBox]::Show($front, "$name was removed.", $name) | Out-Null
}
catch {
    [Windows.Forms.MessageBox]::Show($front, "$name could not be removed completely.`n`n$($_.Exception.Message)", $name, 'OK', 'Error') | Out-Null
    exit 1
}
