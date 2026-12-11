#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$PackageDirectory,
    [ValidateSet('linux-x64','linux-arm64','osx-x64','osx-arm64','win-x64')][string]$RuntimeIdentifier = [Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier,
    [switch]$RunGraphics,
    [switch]$RunNativeDesktop,
    [string]$WorkDirectory
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (!$PackageDirectory) { $PackageDirectory = Join-Path $root 'artifacts/desktopgl-packages' }
$PackageDirectory = [IO.Path]::GetFullPath($PackageDirectory)
[xml]$properties = Get-Content (Join-Path $root 'Extensions/ProjectZ.Package.props')
$version = $properties.Project.PropertyGroup.Version
$temp = if ($WorkDirectory) { [IO.Path]::GetFullPath($WorkDirectory) } else { Join-Path ([IO.Path]::GetTempPath()) ('ProjectZ-DesktopGL-' + [Guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory -Force $temp | Out-Null
$feed = [Security.SecurityElement]::Escape($PackageDirectory)
Set-Content (Join-Path $temp 'NuGet.Config') "<configuration><packageSources><clear/><add key=`"local`" value=`"$feed`"/><add key=`"nuget.org`" value=`"https://api.nuget.org/v3/index.json`"/></packageSources></configuration>"

function Assert-LinuxNativeArchitecture([string]$Path) {
    # ELF64 is little endian on both Linux targets. e_machine is at byte 18.
    $expectedMachine = if ($RuntimeIdentifier -eq 'linux-arm64') { 183 } else { 62 }
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($Path))
    try {
        $format = [Convert]::ToHexString($reader.ReadBytes(6))
        $reader.BaseStream.Position = 18
        if ($format -ne '7F454C460201' -or $reader.ReadUInt16() -ne $expectedMachine) {
            throw "$Path does not contain a $RuntimeIdentifier ELF binary."
        }
    } finally { $reader.Dispose() }
}

foreach ($platform in @('Linux', 'macOS')) {
    $package = Join-Path $PackageDirectory "ProjectZ.$platform.$version.nupkg"
    if (!(Test-Path -LiteralPath $package)) { throw "Missing package: $package" }
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entries = @($archive.Entries.FullName)
        foreach ($required in @('lib/net8.0/ProjectZ.dll','lib/net8.0/ProjectZ.VectorText.dll','lib/net11.0/ProjectZ.dll','lib/net11.0/ProjectZ.VectorText.dll','DESKTOPGL.md','THIRD-PARTY-NOTICES.md','ThirdParty/ProjectZSans/OFL.txt')) {
            if ($entries -notcontains $required) { throw "Missing $required in $package" }
        }
        $nuspec = $archive.Entries | Where-Object FullName -Like '*.nuspec'
        $reader = [IO.StreamReader]::new($nuspec.Open())
        try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $dependencies = @($manifest.SelectNodes('//*[local-name()="dependency"]') | ForEach-Object id | Sort-Object -Unique)
        if (($dependencies -join ',') -ne 'LibTessDotNet,MonoGame.Framework.DesktopGL') { throw "Unexpected dependencies in $package" }
        if ($entries | Where-Object { $_ -match '(^tools/|\.exe$|\.pdb$|\.log$|\.vb$|\.cs$|\.fx$)' }) { throw "Unexpected runtime/source payload in $package" }
    } finally { $archive.Dispose() }
    $consumer = Join-Path $temp $platform
    New-Item -ItemType Directory -Force $consumer | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'Consumer.csproj') $consumer
    Copy-Item (Join-Path $PSScriptRoot '*.cs') $consumer
    $project = Join-Path $consumer 'Consumer.csproj'
    $argsForBuild = @("-p:ProjectZPlatform=$platform", "-p:ProjectZVersion=$version", "-p:RestorePackagesPath=$temp/packages", '-p:UseSharedCompilation=false')
    dotnet restore $project --configfile (Join-Path $temp 'NuGet.Config') @argsForBuild --nologo
    if ($LASTEXITCODE -ne 0) { throw "$platform independent consumer restore failed." }
    dotnet build $project -c Release --no-restore @argsForBuild --nologo -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw "$platform independent consumer build failed." }
    dotnet (Join-Path $consumer 'bin/Release/net11.0/Consumer.dll')
    if ($LASTEXITCODE -ne 0) { throw "$platform independent consumer runtime checks failed." }
    $publish = Join-Path $consumer "publish/$RuntimeIdentifier"
    dotnet publish $project -c Release -r $RuntimeIdentifier --self-contained false -o $publish @argsForBuild "-p:RestoreConfigFile=$temp/NuGet.Config" --nologo -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw "$platform $RuntimeIdentifier publish failed." }
    foreach ($name in @('ProjectZ.dll','ProjectZ.VectorText.dll','MonoGame.Framework.dll')) {
        if (!(Test-Path (Join-Path $publish $name))) { throw "$platform publish omitted $name" }
    }
    $nativeFiles = switch -Wildcard ($RuntimeIdentifier) {
        'linux-*' { 'Consumer', 'libSDL2-2.0.so.0', 'libopenal.so' }
        'osx-*' {
            'Consumer', 'libSDL2-2.0.0.dylib', 'libopenal.dylib'
            if ($platform -eq 'macOS') { 'libProjectZDesktopCapture.dylib' }
        }
        'win-*' { 'SDL2.dll', 'openal.dll' }
    }
    foreach ($name in $nativeFiles) {
        $path = Join-Path $publish $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "$platform $RuntimeIdentifier publish omitted $name." }
        if ($RuntimeIdentifier.StartsWith('linux-')) { Assert-LinuxNativeArchitecture $path }
        if ($IsMacOS -and $RuntimeIdentifier.StartsWith('osx-')) {
            [string[]]$architectures = if ($name -ne 'Consumer') { 'arm64', 'x86_64' } elseif ($RuntimeIdentifier -eq 'osx-arm64') { 'arm64' } else { 'x86_64' }
            & xcrun lipo $path -verify_arch @architectures
            if ($LASTEXITCODE -ne 0) { throw "$name must contain the requested macOS architectures ($architectures)." }
        }
    }
    if (Get-ChildItem $publish -Recurse -File | Where-Object Name -Match '^(PresentationFramework|PresentationCore|WindowsBase|System.Windows.Forms|SocketJack|WebView2Loader|mgruntime)\.') { throw 'Windows-only dependencies leaked into publish output.' }
    if ($RunGraphics) {
        dotnet (Join-Path $publish 'Consumer.dll') --graphics --desktop-blur
        if ($LASTEXITCODE -ne 0) { throw "$platform native graphics smoke failed." }
        if ($RunNativeDesktop) {
            dotnet (Join-Path $publish 'Consumer.dll') --graphics --desktop-blur --native-desktop
            if ($LASTEXITCODE -ne 0) { throw "$platform desktop exclusion checks failed (exit $LASTEXITCODE)." }
        }
    }
}
Write-Host "DesktopGL package consumers passed ($RuntimeIdentifier). Verification files: $temp"
