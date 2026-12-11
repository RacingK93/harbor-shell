param([string]$MakeNsis)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path $PSScriptRoot -Parent
[xml]$taskProject = Get-Content -LiteralPath (Join-Path $taskRoot 'src\HarborShell\HarborShell.csproj')
$taskVersion = [string]$taskProject.Project.PropertyGroup.Version
$taskSource = Join-Path $taskRoot 'release\portable\HarborShell.exe'
if (-not (Test-Path -LiteralPath $taskSource)) { throw 'Run scripts/build.ps1 first.' }
if (-not $MakeNsis) {
    $taskCommand = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($taskCommand) { $MakeNsis = $taskCommand.Source }
    elseif (Test-Path -LiteralPath (Join-Path $taskRoot '.tools\nsis\nsis-3.11\makensis.exe')) { $MakeNsis = Join-Path $taskRoot '.tools\nsis\nsis-3.11\makensis.exe' }
    elseif (Test-Path -LiteralPath 'C:\Program Files (x86)\NSIS\makensis.exe') { $MakeNsis = 'C:\Program Files (x86)\NSIS\makensis.exe' }
}
if (-not $MakeNsis) { throw 'Install NSIS 3 or pass -MakeNsis with its absolute path.' }
$taskOutput = Join-Path $taskRoot "release\HarborShell-$taskVersion-Windows-x64-Setup.exe"
Push-Location $PSScriptRoot
try {
    & $MakeNsis /INPUTCHARSET UTF8 "/DSHELL_VERSION=$taskVersion" "/DSHELL_SOURCE=$taskSource" "/DSHELL_OUTPUT=$taskOutput" installer.nsi
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
} finally { Pop-Location }
$taskHash = (Get-FileHash -LiteralPath $taskOutput -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$taskOutput.sha256", "$taskHash  $([System.IO.Path]::GetFileName($taskOutput))`n")
Write-Output "Created: $taskOutput"
