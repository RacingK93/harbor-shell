param([switch]$FrameworkDependent, [string]$Dotnet)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path $PSScriptRoot -Parent
if (-not $Dotnet) { $Dotnet = $env:HARBOR_SHELL_DOTNET }
if (-not $Dotnet) {
    $candidates = @((Join-Path $taskRoot '.tools\dotnet\dotnet.exe'), 'D:\lab\ftp\.tools\dotnet\dotnet.exe')
    $Dotnet = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $Dotnet) { $Dotnet = 'dotnet' }
$taskVariant = if ($FrameworkDependent) { 'framework-dependent' } else { 'portable' }
$taskOutput = Join-Path $taskRoot "release\$taskVariant"
$taskSelfContained = (-not $FrameworkDependent).ToString().ToLowerInvariant()
& $Dotnet publish (Join-Path $taskRoot 'src\HarborShell\HarborShell.csproj') -c Release -r win-x64 --self-contained $taskSelfContained -p:PublishSingleFile=true "-p:EnableCompressionInSingleFile=$taskSelfContained" -o $taskOutput
if ($LASTEXITCODE -ne 0) { throw 'Harbor Shell publish failed.' }
$taskName = if ($FrameworkDependent) { 'HarborShell-1.0.0-Windows-x64-FrameworkDependent.exe' } else { 'HarborShell-1.0.0-Windows-x64.exe' }
$taskExe = Join-Path $taskRoot "release\$taskName"
Copy-Item -LiteralPath (Join-Path $taskOutput 'HarborShell.exe') -Destination $taskExe
$taskHash = (Get-FileHash -LiteralPath $taskExe -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$taskExe.sha256", "$taskHash  $taskName`n")
Write-Output "Created: $taskExe"
