<#
.SYNOPSIS
  Registers the package made by New-StorePackage.ps1, starts Unplug from it, checks it and removes it.
  Turns on Windows' developer mode, because the package is not signed. Meant for a build server.
#>
param([ValidateSet('x64', 'ARM64')] [string] $Platform = 'x64', [string] $Screenshot)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$msix = Resolve-Path "dist/Unplug-$version-win-$($Platform.ToLowerInvariant()).msix"
function Wait-Until([string] $What, [scriptblock] $Condition) {
    foreach ($i in 1..60) { if (& $Condition) { Write-Host "OK: $What"; return }; Start-Sleep -Milliseconds 500 }
    Get-ChildItem "$env:LOCALAPPDATA\Unplug", "$env:LOCALAPPDATA\Packages\*Unplug*" -Recurse -Filter errors.log -ErrorAction SilentlyContinue | Get-Content
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction SilentlyContinue | ForEach-Object Message
    throw "Not true after 30 seconds: $What"
}

$folder = Join-Path ([IO.Path]::GetTempPath()) 'unplug-store'
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($msix, $folder)
# The Store refuses a package that needs a runtime installed separately (policy 10.2.4.1).
foreach ($file in 'Unplug.exe', 'Unplug.Tray.exe', 'Unplug.Tray.dll', 'Unplug.Core.dll', 'hostfxr.dll', 'System.Private.CoreLib.dll', 'Microsoft.UI.Xaml.dll', 'app.ico', 'resources.pri') {
    if (-not (Test-Path "$folder/$file")) { throw "$file is missing from the package" }
}
[xml] $manifest = Get-Content "$folder/AppxManifest.xml"
Write-Host "Depends on: $(@($manifest.Package.Dependencies.ChildNodes | ForEach-Object { $_.Name }) -join ', ')"
if ($manifest.GetElementsByTagName('PackageDependency').Count) { throw 'The package depends on another package' }

Remove-Item "$folder/AppxBlockMap.xml", "$folder/``[Content_Types``].xml" -ErrorAction SilentlyContinue
reg add 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' /t REG_DWORD /f /v AllowDevelopmentWithoutDevLicense /d 1 | Out-Null
Import-Module Appx -UseWindowsPowerShell -WarningAction SilentlyContinue
Add-AppxPackage -Register "$folder/AppxManifest.xml"
$package = Get-AppxPackage -Name $manifest.Package.Identity.Name
if (-not $package) { throw 'The package is not registered' }
Write-Host "OK: registered $($package.PackageFullName)"

Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!Unplug"
Wait-Until 'the window is open' { (Get-Process Unplug -ErrorAction SilentlyContinue).MainWindowHandle -gt 0 }
Wait-Until 'the background program is running' { Get-Process Unplug.Tray -ErrorAction SilentlyContinue }
Start-Sleep 8
if (@(Get-Process Unplug, Unplug.Tray -ErrorAction SilentlyContinue).Count -ne 2) { throw 'A program closed by itself' }
Write-Host 'OK: both programs stay open'

# The settings page, through the same interface that screen readers use.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$window = [Windows.Automation.AutomationElement]::FromHandle((Get-Process Unplug).MainWindowHandle)
function Find([string] $Property, [string] $Value) {
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::$Property, $Value)
    $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
}
(Find NameProperty 'Settings').GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
Wait-Until 'the settings page is open' { Find AutomationIdProperty 'Startup' }
if (Find AutomationIdProperty 'CheckNow') { throw 'The package offers an update check' }
Write-Host 'OK: no update check'
$toggle = (Find AutomationIdProperty 'Startup').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
if ($toggle.Current.ToggleState -ne 'Off') { throw 'Start with Windows is on before the user asked' }
$toggle.Toggle()
Start-Sleep 3
if ($toggle.Current.ToggleState -ne 'On') { throw 'Start with Windows could not be turned on' }
$state = Get-ItemProperty "HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\$($package.PackageFamilyName)\UnplugTray" -ErrorAction SilentlyContinue
Write-Host "Startup task state in Windows: $($state.State)"
if ($state.State -ne 2) { throw 'Windows did not turn on the startup task' }
$toggle.Toggle()
Start-Sleep 3
if ($toggle.Current.ToggleState -ne 'Off') { throw 'Start with Windows could not be turned off' }
Write-Host 'OK: Start with Windows turns on and off'

if ($Screenshot) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $area = [Windows.Forms.SystemInformation]::VirtualScreen
    $image = [Drawing.Bitmap]::new($area.Width, $area.Height)
    [Drawing.Graphics]::FromImage($image).CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $image.Save((Join-Path $PWD $Screenshot))
}
Remove-AppxPackage $package.PackageFullName
Wait-Until 'both programs are closed' { -not (Get-Process Unplug, Unplug.Tray -ErrorAction SilentlyContinue) }
if (Get-AppxPackage -Name $package.Name) { throw 'The package is still installed' }
Write-Host 'OK: removed'
