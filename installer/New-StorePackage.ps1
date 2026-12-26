<#
.SYNOPSIS
  Builds the unsigned Microsoft Store packages (MSIX) for x64 and ARM64 and the bundle of both in dist. See docs/store.md.
.EXAMPLE
  ./installer/New-StorePackage.ps1
#>
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
# Quote every -p: argument: a function would split it at the colon.
function Invoke-DotNet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed ($LASTEXITCODE)" } }

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
# The Store takes only final releases, and wants the fourth number to be zero.
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "'$version' is not a final version" }
$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" |
    Sort-Object { [version] $_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $makeappx) { throw 'makeappx.exe was not found. Install the Windows SDK.' }

$work = Join-Path $PWD 'publish/store'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force dist, "$work/bundle" | Out-Null

$manifest = Join-Path $PWD 'src/Unplug.App/Package.appxmanifest'
$original = [IO.File]::ReadAllText($manifest)
try {
    [IO.File]::WriteAllText($manifest, [regex]::Replace($original, '(<Identity\b[^>]*\bVersion=")[^"]*', "`${1}$version.0"))
    foreach ($platform in 'x64', 'ARM64') {
        $rid = "win-$($platform.ToLowerInvariant())"
        Invoke-DotNet publish src/Unplug.Tray -c Release -r $rid -o "$work/tray-$rid"
        Invoke-DotNet build src/Unplug.App -c Release --no-incremental "-p:Platform=$platform" "-p:WindowsPackageType=MSIX" `
            "-p:TrayDir=$work/tray-$rid/" "-p:GenerateAppxPackageOnBuild=true" "-p:AppxPackageSigningEnabled=false" `
            "-p:AppxBundle=Never" "-p:AppxSymbolPackageEnabled=false" "-p:AppxPackageDir=$work/$rid/"
        $built = Get-ChildItem "$work/$rid" -Recurse -Filter Unplug*.msix | Select-Object -First 1
        if (-not $built) { throw "No package was built for $platform" }
        Copy-Item $built.FullName "$work/bundle/Unplug-$version-$rid.msix"
    }
}
finally { [IO.File]::WriteAllText($manifest, $original) }

Copy-Item "$work/bundle/*.msix" dist
& $makeappx.FullName bundle /d "$work/bundle" /p "dist/Unplug-$version.msixbundle" /bv "$version.0" /o
if ($LASTEXITCODE -ne 0) { throw "makeappx failed ($LASTEXITCODE)" }
Get-ChildItem "dist/Unplug-$version*.msix*" | Select-Object Name, Length
