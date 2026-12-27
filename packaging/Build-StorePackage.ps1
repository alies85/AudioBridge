param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9.-]{3,50}$')][string]$IdentityName,
    [Parameter(Mandatory)][string]$Publisher,
    [Parameter(Mandatory)][string]$PublisherDisplayName,
    [version]$Version = '1.0.0.0',
    [string]$PackagesPath
)

$ErrorActionPreference = 'Stop'
if ($Version.Major -lt 1 -or $Version.Build -lt 0 -or $Version.Revision -ne 0) {
    throw 'Use a four-part Store version with a nonzero major version and zero revision.'
}

$makeAppx = Get-Command makeappx.exe -ErrorAction SilentlyContinue
if ($makeAppx) {
    $packTool = $makeAppx.Source
} else {
    $kitRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $packTool = Get-ChildItem -LiteralPath $kitRoot -Directory |
        Where-Object Name -Match '^10\.\d+\.\d+\.\d+$' |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\makeappx.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
}
if (-not $packTool) { throw 'Install the Windows SDK to get MakeAppx.' }

$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src\AudioBridge\AudioBridge.WinUI.csproj'
$artifacts = Join-Path $root 'artifacts'
$packageRoot = Join-Path $artifacts ('store-' + [Guid]::NewGuid().ToString('N'))
$assets = Join-Path $packageRoot 'Assets'
$options = @('-p:WindowsAppSDKSelfContained=true', '-p:WindowsAppSdkBootstrapInitialize=false')
if ($PackagesPath) {
    $options += "-p:RestorePackagesPath=$PackagesPath"
}
dotnet publish $project -c Release -r win-x64 --self-contained true -o $packageRoot @options
if ($LASTEXITCODE -ne 0) { throw 'Could not publish AudioBridge.' }

New-Item -ItemType Directory -Path $assets | Out-Null
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Image]::FromFile((Join-Path $PSScriptRoot 'AudioBridge.png'))
try {
    $sizes = @{ StoreLogo = 50; Square150x150Logo = 150; Square44x44Logo = 44 }
    foreach ($size in $sizes.GetEnumerator()) {
        $tile = [Drawing.Bitmap]::new($icon, $size.Value, $size.Value)
        try { $tile.Save((Join-Path $assets ($size.Key + '.png')), [Drawing.Imaging.ImageFormat]::Png) }
        finally { $tile.Dispose() }
    }
} finally {
    $icon.Dispose()
}

[xml]$manifest = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.xml')
$manifest.Package.Identity.SetAttribute('Name', $IdentityName)
$manifest.Package.Identity.SetAttribute('Publisher', $Publisher)
$manifest.Package.Identity.SetAttribute('Version', $Version.ToString())
$manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$manifest.Save((Join-Path $packageRoot 'AppxManifest.xml'))

$package = Join-Path $artifacts "AudioBridge-$Version-x64.msix"
& $packTool pack /d $packageRoot /p $package /o
if ($LASTEXITCODE -ne 0) { throw 'MakeAppx could not create a valid package.' }
Get-Item -LiteralPath $package
