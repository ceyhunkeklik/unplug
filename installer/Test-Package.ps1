<#
.SYNOPSIS
  Installs the package made by New-Package.ps1, starts Unplug, updates it and uninstalls it, both while it is running,
  and checks each step.
  Needs administrator rights. Meant for a build server, because it closes a running Unplug.
#>
param([ValidateSet('x64', 'ARM64')] [string] $Platform = 'x64')

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$rid = "win-$($Platform.ToLowerInvariant())"
$msi = Resolve-Path "dist/Unplug-$version-$rid-setup.msi"
# The same files with a higher version, to stand in for the next release.
dotnet build installer/Unplug.Installer.wixproj --no-incremental -c Release "-p:Platform=$Platform" "-p:PublishDir=$PWD/publish/Unplug-$version-$rid-portable/" -p:Version=99.0.0 -p:OutputName=Unplug-next
if ($LASTEXITCODE -ne 0) { throw 'The newer package could not be built' }
$next = Resolve-Path "installer/bin/$Platform/Release/Unplug-next.msi"
$folder = "$env:ProgramFiles\Unplug"

function Invoke-Installer([string] $Action, [string] $Package) {
    $log = Join-Path $env:TEMP "unplug$Action.log"
    $code = (Start-Process msiexec "/$Action `"$Package`" /qn /norestart /l*v `"$log`"" -Wait -PassThru).ExitCode
    if ($code -ne 0) { Get-Content $log -Tail 60; throw "msiexec /$Action failed ($code)" }
}
function Wait-Until([string] $What, [scriptblock] $Condition) {
    foreach ($i in 1..60) { if (& $Condition) { Write-Host "OK: $What"; return }; Start-Sleep -Milliseconds 500 }
    Get-Content "$env:LOCALAPPDATA\Unplug\errors.log" -ErrorAction SilentlyContinue
    throw "Not true after 30 seconds: $What"
}

Invoke-Installer i $msi
Wait-Until 'the programs are installed' { (Test-Path "$folder\Unplug.exe") -and (Test-Path "$folder\Unplug.Tray.exe") }
Start-Process "$folder\Unplug.exe"
Wait-Until 'the window is open' { (Get-Process Unplug -ErrorAction SilentlyContinue).MainWindowHandle -gt 0 }
Wait-Until 'the background program is running' { Get-Process Unplug.Tray -ErrorAction SilentlyContinue }
Start-Sleep 3
if (-not (Get-Process Unplug -ErrorAction SilentlyContinue)) { throw 'The window closed by itself' }
$files = (Get-ChildItem $folder -Recurse -File).Count
$old = (Get-Process Unplug.Tray).Id
Invoke-Installer i $next
Wait-Until 'the update started a new background program' { $p = Get-Process Unplug.Tray -ErrorAction SilentlyContinue; $p -and $p.Id -ne $old }
if ((Get-ChildItem $folder -Recurse -File).Count -ne $files) { throw 'The update lost or added files' }
$entries = @(Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\* | Where-Object DisplayName -like 'Unplug*')
if ($entries.Count -ne 1 -or $entries[0].DisplayVersion -notlike '99.*') { throw "Expected only the new version, found: $($entries.DisplayVersion)" }
Write-Host 'OK: only the new version is installed'
Invoke-Installer x $next
Wait-Until 'both programs are closed' { -not (Get-Process Unplug, Unplug.Tray -ErrorAction SilentlyContinue) }
Wait-Until 'the programs are removed' { -not (Test-Path "$folder\Unplug.exe") }
