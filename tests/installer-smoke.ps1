param([string]$Installer = (Join-Path (Split-Path $PSScriptRoot -Parent) 'release\HarborShell-1.0.0-Windows-x64-Setup.exe'))
$ErrorActionPreference = 'Stop'
$taskReg = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HarborShell'
$taskShortcut = Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs\Harbor Shell'
if ((Test-Path $taskReg) -or (Test-Path 'HKCU:\Software\HarborShell') -or (Test-Path -LiteralPath $taskShortcut)) { throw 'An existing Harbor Shell installation was found. Use a clean Windows account for this smoke test.' }
$taskRoot = Split-Path $PSScriptRoot -Parent
$taskTarget = Join-Path $taskRoot ('.tools\installer-smoke-' + [Guid]::NewGuid().ToString('N'))
$taskSetup = Start-Process -FilePath $Installer -ArgumentList @('/S', "/D=$taskTarget") -PassThru -WindowStyle Hidden
if (-not $taskSetup.WaitForExit(60000)) { throw 'Installation timed out.' }
if ($taskSetup.ExitCode -ne 0) { throw "Installation failed: $($taskSetup.ExitCode)" }
try {
    $taskApp = Join-Path $taskTarget 'HarborShell.exe'
    if (-not (Test-Path -LiteralPath $taskApp)) { throw 'Installed executable missing.' }
    if (-not (Test-Path -LiteralPath (Join-Path $taskShortcut 'Harbor Shell.lnk'))) { throw 'Start Menu shortcut missing.' }
    if (-not (Test-Path -LiteralPath (Join-Path $taskShortcut '卸载 Harbor Shell.lnk'))) { throw 'Uninstall shortcut missing.' }
    $taskEntry = Get-ItemProperty $taskReg
    if ($taskEntry.DisplayVersion -ne '1.0.0' -or $taskEntry.InstallLocation -ne $taskTarget) { throw 'Uninstall registry entry is incorrect.' }
    $taskSource = Join-Path $taskRoot 'release\portable\HarborShell.exe'
    if ((Get-FileHash -LiteralPath $taskApp).Hash -ne (Get-FileHash -LiteralPath $taskSource).Hash) { throw 'Installed executable hash mismatch.' }
    $taskInfo = New-Object System.Diagnostics.ProcessStartInfo
    $taskInfo.FileName = $taskApp; $taskInfo.UseShellExecute = $false; $taskInfo.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    $taskInfo.EnvironmentVariables['HARBOR_SHELL_DATA_DIR'] = Join-Path $taskTarget 'test-settings'
    $taskProcess = [System.Diagnostics.Process]::Start($taskInfo)
    try { if ($taskProcess.WaitForExit(3000)) { throw 'Installed application exited unexpectedly.' }; $taskProcess.Refresh(); if (-not $taskProcess.Responding) { throw 'Installed application is unresponsive.' } }
    finally { if (-not $taskProcess.HasExited) { $taskProcess.Kill(); $taskProcess.WaitForExit() }; $taskProcess.Dispose() }
    Write-Output 'PASS silent install, executable hash, shortcuts, uninstall entry, installed application launch'
} finally {
    $taskUninstaller = Join-Path $taskTarget 'Uninstall.exe'
    if (Test-Path -LiteralPath $taskUninstaller) {
        $taskUninstall = Start-Process -FilePath $taskUninstaller -ArgumentList '/S' -PassThru -WindowStyle Hidden
        if (-not $taskUninstall.WaitForExit(60000)) { throw 'Uninstallation timed out.' }
        for ($taskAttempt = 0; $taskAttempt -lt 20 -and (Test-Path $taskReg); $taskAttempt++) { Start-Sleep -Milliseconds 250 }
        if ((Test-Path $taskReg) -or (Test-Path -LiteralPath (Join-Path $taskTarget 'HarborShell.exe')) -or (Test-Path -LiteralPath $taskShortcut)) { throw 'Uninstall left application artifacts.' }
        Write-Output 'PASS silent uninstall removed application, shortcuts and uninstall registry entries'
    }
}
