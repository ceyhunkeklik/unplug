<#
.SYNOPSIS
  Installs the package made by New-Package.ps1, starts Unplug, uninstalls it while it is running and checks each step.
  Needs administrator rights. Meant for a build server, because it closes a running Unplug.
#>
param([ValidateSet('x64', 'ARM64')] [string] $Platform = 'x64')

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$msi = Resolve-Path "dist/Unplug-$version-win-$($Platform.ToLowerInvariant())-setup.msi"
$folder = "$env:ProgramFiles\Unplug"

function Invoke-Installer([string] $Action) {
    $log = Join-Path $env:TEMP "unplug$Action.log"
    $code = (Start-Process msiexec "/$Action `"$msi`" /qn /norestart /l*v `"$log`"" -Wait -PassThru).ExitCode
    if ($code -ne 0) { Get-Content $log -Tail 60; throw "msiexec /$Action failed ($code)" }
}
function Wait-Until([string] $What, [scriptblock] $Condition) {
    foreach ($i in 1..60) { if (& $Condition) { Write-Host "OK: $What"; return }; Start-Sleep -Milliseconds 500 }
    Get-Content "$env:LOCALAPPDATA\Unplug\errors.log" -ErrorAction SilentlyContinue
    throw "Not true after 30 seconds: $What"
}

Invoke-Installer i
Wait-Until 'the programs are installed' { (Test-Path "$folder\Unplug.exe") -and (Test-Path "$folder\Unplug.Tray.exe") }
Start-Process "$folder\Unplug.exe"
Wait-Until 'the window is open' { (Get-Process Unplug -ErrorAction SilentlyContinue).MainWindowHandle -gt 0 }
Wait-Until 'the background program is running' { Get-Process Unplug.Tray -ErrorAction SilentlyContinue }
Start-Sleep 3
if (-not (Get-Process Unplug -ErrorAction SilentlyContinue)) { throw 'The window closed by itself' }
Invoke-Installer x
Wait-Until 'both programs are closed' { -not (Get-Process Unplug, Unplug.Tray -ErrorAction SilentlyContinue) }
Wait-Until 'the programs are removed' { -not (Test-Path "$folder\Unplug.exe") }
