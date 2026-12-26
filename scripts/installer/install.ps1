# Installs Instagram Desktop for the current user. The setup file runs this next to app.zip.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, System.IO.Compression.FileSystem
$name = 'Instagram Desktop'
$programs = Join-Path $env:LOCALAPPDATA 'Programs'
$target = Join-Path $programs 'InstagramDesktop'
$new = "$target.new"
$old = "$target.old"
$exe = Join-Path $target 'InstagramDesktop.App.exe'

$form = New-Object Windows.Forms.Form -Property @{
    Text = $name; ClientSize = '380,96'; StartPosition = 'CenterScreen'; FormBorderStyle = 'FixedDialog'
    ControlBox = $false; Font = New-Object Drawing.Font('Segoe UI', 10)
}
$text = New-Object Windows.Forms.Label -Property @{ Text = "Installing $name"; AutoSize = $true; Location = '20,20' }
$bar = New-Object Windows.Forms.ProgressBar -Property @{ Location = '20,52'; Size = '340,14'; Maximum = 100 }
$form.Controls.AddRange(@($text, $bar))

try {
    $form.Show()
    [Windows.Forms.Application]::DoEvents()

    # The files of a running app can't be replaced, so it is asked to close first.
    $running = @(Get-Process InstagramDesktop.App -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
    foreach ($process in $running) {
        # Without its window it goes on by the clock, so it has a signal of its own to end. Versions before 1.1.0 only have the window.
        $quit = $null
        if ([Threading.EventWaitHandle]::TryOpenExisting("InstagramDesktop.Quit.$($process.Id)", [ref]$quit)) { [void]$quit.Set() }
        else { [void]$process.CloseMainWindow() }
        if (-not $process.WaitForExit(10000)) { throw "$name is still open. Close it and run the setup again." }
    }

    foreach ($folder in $new, $old) { if (Test-Path $folder) { Remove-Item -Recurse -Force $folder } }
    New-Item -ItemType Directory -Force $new | Out-Null
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $PSScriptRoot 'app.zip'))
    try {
        $done = 0
        foreach ($entry in $zip.Entries) {
            $file = [IO.Path]::GetFullPath((Join-Path $new $entry.FullName))
            if (-not $file.StartsWith("$new\")) { throw 'The setup file is damaged.' }
            if ($entry.Name) {
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file)) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file, $true)
            }
            $done++
            $bar.Value = [int](100 * $done / $zip.Entries.Count)
            [Windows.Forms.Application]::DoEvents()
        }
    }
    finally { $zip.Dispose() }

    # The old version stays until the new one is complete, and comes back if the change fails.
    if (Test-Path $target) { Move-Item $target $old }
    try { Move-Item $new $target }
    catch {
        if (Test-Path $old) { Move-Item $old $target }
        throw
    }
    if (Test-Path $old) { Remove-Item -Recurse -Force $old -ErrorAction SilentlyContinue }

    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"))
    $link.TargetPath = $exe
    $link.WorkingDirectory = $target
    $link.Description = 'Instagram for Windows, for personal use'
    $link.Save()

    # This lists it in Windows Settings under Installed apps.
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\InstagramDesktop'
    New-Item -Force $key | Out-Null
    $size = [int]((Get-ChildItem -Recurse -File $target | Measure-Object Length -Sum).Sum / 1KB)
    $remove = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$target\uninstall.ps1`""
    @{
        DisplayName = $name; DisplayIcon = $exe; DisplayVersion = (Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]
        Publisher = 'Personal build'; InstallLocation = $target; UninstallString = $remove
    }.GetEnumerator() | ForEach-Object { New-ItemProperty -Force -Path $key -Name $_.Key -Value $_.Value | Out-Null }
    foreach ($flag in 'NoModify', 'NoRepair') { New-ItemProperty -Force -Path $key -Name $flag -Value 1 -PropertyType DWord | Out-Null }
    New-ItemProperty -Force -Path $key -Name EstimatedSize -Value $size -PropertyType DWord | Out-Null

    $form.Close()
    Start-Process $exe
}
catch {
    $form.Close()
    [Windows.Forms.MessageBox]::Show("$name could not be installed.`n`n$($_.Exception.Message)", $name, 'OK', 'Error') | Out-Null
    exit 1
}
