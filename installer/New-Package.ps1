<#
.SYNOPSIS
  Publishes Unplug for one platform and makes its portable zip and Windows Installer package in dist.
.EXAMPLE
  ./installer/New-Package.ps1 -Platform x64
#>
param([ValidateSet('x64', 'ARM64')] [string] $Platform = 'x64')

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
function Invoke-DotNet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed ($LASTEXITCODE)" } }

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$rid = "win-$($Platform.ToLowerInvariant())"
$name = "Unplug-$version-$rid-portable"
$out = Join-Path $PWD "publish/$name"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force dist | Out-Null

# Both programs share one folder and one self-contained .NET. The window goes last, because it brings more of it.
Invoke-DotNet publish src/Unplug.Tray -c Release -r $rid -o $out
Invoke-DotNet publish src/Unplug.App -c Release "-p:Platform=$Platform" -o $out
Get-ChildItem $out -Recurse -Filter *.pdb | Remove-Item
Copy-Item LICENSE, THIRD-PARTY-NOTICES.md $out
foreach ($file in 'Unplug.exe', 'Unplug.Tray.exe', 'Unplug.Core.dll', 'Unplug.pri', 'app.ico', 'hostfxr.dll') {
    if (-not (Test-Path "$out/$file")) { throw "$file is missing from the published app" }
}

Compress-Archive -Path $out -DestinationPath "dist/$name.zip" -Force
$setup = "Unplug-$version-$rid-setup"
Invoke-DotNet build installer/Unplug.Installer.wixproj -c Release "-p:Platform=$Platform" "-p:PublishDir=$out\" "-p:OutputName=$setup"
Copy-Item "installer/bin/$Platform/Release/$setup.msi" dist/
Get-ChildItem "dist/Unplug-$version-$rid-*" | Select-Object Name, Length
