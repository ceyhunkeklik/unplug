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
    $process = Start-Process msiexec "/$Action `"$Package`" /qn /norestart /l*v `"$log`"" -PassThru
    # Not -Wait, which would also wait for the background program that the installer starts again after an update.
    # Reading the handle keeps the exit code available.
    $null = $process.Handle
    if (-not $process.WaitForExit(180000)) { Get-Content $log -Tail 60; throw "msiexec /$Action did not finish" }
    if ($process.ExitCode -ne 0) { Get-Content $log -Tail 60; throw "msiexec /$Action failed ($($process.ExitCode))" }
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
$old = (Get-Process Unplug.Tray).Id
Start-Sleep 5
if (-not (Get-Process Unplug -ErrorAction SilentlyContinue)) { throw 'The window closed by itself' }
if ((Get-Process Unplug.Tray -ErrorAction SilentlyContinue).Id -ne $old) {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddMinutes(-2) } -ErrorAction SilentlyContinue | ForEach-Object Message
    throw 'The background program ended by itself'
}
Write-Host 'OK: both programs stay open'
$files = (Get-ChildItem $folder -Recurse -File).Count
Invoke-Installer i $next
Wait-Until 'the update started a new background program' { $p = Get-Process Unplug.Tray -ErrorAction SilentlyContinue; $p -and $p.Id -ne $old }
if ((Get-ChildItem $folder -Recurse -File).Count -ne $files) { throw 'The update lost or added files' }
$entries = @(Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\* | Where-Object DisplayName -like 'Unplug*')
if ($entries.Count -ne 1 -or $entries[0].DisplayVersion -notlike '99.*') { throw "Expected only the new version, found: $($entries.DisplayVersion)" }
Write-Host 'OK: only the new version is installed'
Invoke-Installer x $next
Wait-Until 'both programs are closed' { -not (Get-Process Unplug, Unplug.Tray -ErrorAction SilentlyContinue) }
Wait-Until 'the programs are removed' { -not (Test-Path "$folder\Unplug.exe") }
