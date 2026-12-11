param(
    [Parameter(Mandatory)][string]$PackagePath,
    [ValidateSet('win-x64', 'win-arm64')][string]$RuntimeIdentifier = 'win-x64',
    [string]$WorkDirectory
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packageFile = (Resolve-Path -LiteralPath $PackagePath).Path
$feedDirectory = Split-Path -Parent $packageFile
$archive = [IO.Compression.ZipFile]::OpenRead($packageFile)
try {
    $manifest = @($archive.Entries | Where-Object FullName -Like '*.nuspec')
    if ($manifest.Count -ne 1) { throw 'Expected one package manifest.' }
    $reader = [IO.StreamReader]::new($manifest[0].Open())
    try { [xml]$spec = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $forbidden = @('ProjectZ.ModelImport','SocketJack','Silk.NET.Assimp','Microsoft.Web.WebView2')
    foreach ($dependency in $spec.GetElementsByTagName('dependency')) {
        if ($dependency.id -in $forbidden) { throw "Base package has an optional dependency: $($dependency.id)" }
    }
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName -match 'ProjectZ\.ModelImport\.dll$|ProjectZ\.Diagnostics\.(exe|dll)$|tools/xaml-codegen/.+\.(dll|exe)$') {
            throw "Base package contains optional payload: $($entry.FullName)"
        }
    }
    foreach ($framework in 'net8.0-windows7.0', 'net11.0-windows7.0') {
        if (!$archive.GetEntry("lib/$framework/ProjectZ.dll")) { throw "Base package is missing ProjectZ.dll for $framework." }
    }
    if (!@($archive.Entries | Where-Object FullName -Match '^lib/[^/]+/ProjectZ\.VectorText\.dll$').Count) { throw 'Base vector text is missing.' }
    if (!@($archive.Entries | Where-Object FullName -Match '^lib/[^/]+/ProjectZ\.ShaderEditor\.dll$').Count) { throw 'The shader editor worker is missing.' }
    foreach ($path in @('buildTransitive/ProjectZ.ShaderEditor.Worker.runtimeconfig.json','buildTransitive/ProjectZ.ShaderCompiler/mgfxc.dll','buildTransitive/ProjectZ.ShaderCompiler/windows-x64/dxcompiler.dll')) {
        if ($null -eq $archive.GetEntry($path)) { throw "The shader editor package is missing $path." }
    }
    foreach ($rid in 'win-x64', 'win-arm64') {
        foreach ($path in @("runtimes/$rid/native/ProjectZDesktopCapture.dll", "tools/native/$rid/mgruntime.dll")) {
            if (!$archive.GetEntry($path)) { throw "The package is missing $path." }
        }
    }
    if (!$archive.GetEntry('buildTransitive/ProjectZ.ShaderCompiler/windows-arm64/dxcompiler.dll')) { throw 'The ARM64 shader compiler is missing.' }
    $version = [string]$spec.package.metadata.version
} finally { $archive.Dispose() }
[xml]$templateProperties = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../../ProjectTemplate/VS2026/Common/ProjectZ.Graphics.props') -Raw
if ([string]$templateProperties.Project.PropertyGroup.ProjectZFrameworkVersion -ne $version) { throw 'New application templates must use the current smaller base runtime.' }
foreach ($templateDependency in @($templateProperties.Project.ItemGroup.PackageReference)) {
    if ($templateDependency.Include -in @('SocketJack','Silk.NET.Assimp','Microsoft.Web.WebView2','ProjectZ.Diagnostics','ProjectZ.ModelImport')) { throw 'New application templates must not restore optional runtime features by default.' }
}
foreach ($id in @('ProjectZ.ModelImport','ProjectZ.WebView2','ProjectZ.Diagnostics','ProjectZ.XamlTools')) {
    $optionalPath = Join-Path $feedDirectory "$id.$version.nupkg"
    if (!(Test-Path -LiteralPath $optionalPath)) { throw "Missing co-package: $id $version" }
    if ($id -ne 'ProjectZ.XamlTools') {
        $optionalArchive = [IO.Compression.ZipFile]::OpenRead($optionalPath)
        try {
            $optionalSpecEntry = @($optionalArchive.Entries | Where-Object FullName -Like '*.nuspec')[0]
            $optionalReader = [IO.StreamReader]::new($optionalSpecEntry.Open())
            try { [xml]$optionalSpec = $optionalReader.ReadToEnd() } finally { $optionalReader.Dispose() }
            if (!@($optionalSpec.GetElementsByTagName('dependency') | Where-Object id -EQ 'ProjectZ').Count) { throw "$id must restore its base ProjectZ runtime dependency." }
        } finally { $optionalArchive.Dispose() }
    }
}

# External consumers cannot inherit repository targets, source references or cached packages under test.
$consumerRoot = if ($WorkDirectory) { [IO.Path]::GetFullPath($WorkDirectory) }
    else { Join-Path ([IO.Path]::GetTempPath()) ('ProjectZ.PackageConsumer.' + [Guid]::NewGuid().ToString('N')) }
$architecture = $RuntimeIdentifier.Split('-')[1]
$machine = if ($architecture -eq 'arm64') { 0xaa64 } else { 0x8664 }
function Assert-WindowsArchitecture([string]$Path) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($Path))
    try {
        if ($reader.ReadUInt16() -ne 0x5a4d) { throw "Missing DOS header: $Path" }
        $reader.BaseStream.Position = 0x3c
        $reader.BaseStream.Position = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne $machine) {
            throw "Expected a $RuntimeIdentifier PE binary: $Path"
        }
    } finally { $reader.Dispose() }
}
New-Item -ItemType Directory -Path $consumerRoot | Out-Null
$feed = [Security.SecurityElement]::Escape($feedDirectory)
$cache = [Security.SecurityElement]::Escape((Join-Path $consumerRoot 'packages'))
@"
<configuration><packageSources><clear/><add key="package-under-test" value="$feed"/><add key="nuget.org" value="https://api.nuget.org/v3/index.json"/></packageSources><config><add key="globalPackagesFolder" value="$cache"/></config></configuration>
"@ | Set-Content -LiteralPath (Join-Path $consumerRoot 'NuGet.Config') -Encoding utf8
function Invoke-DotNet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Standalone package check failed: $($Arguments[0]); consumer=$consumerRoot" }
}
function New-Consumer([string]$Name, [string]$References) {
    $directory = Join-Path $consumerRoot $Name
    New-Item -ItemType Directory -Path $directory | Out-Null
    @"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0-windows7.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><UseWindowsForms>true</UseWindowsForms><PlatformTarget>$architecture</PlatformTarget><NuGetAudit>true</NuGetAudit><NuGetAuditMode>all</NuGetAuditMode></PropertyGroup><ItemGroup><PackageReference Include="ProjectZ" Version="[$version]" />$References</ItemGroup></Project>
"@ | Set-Content -LiteralPath (Join-Path $directory 'Consumer.csproj') -Encoding utf8
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RuntimeSmoke.cs') -Destination (Join-Path $directory 'Program.cs')
    return $directory
}
$base = New-Consumer 'Base' ''
Invoke-DotNet @('publish',(Join-Path $base 'Consumer.csproj'),'-c','Release','-r',$RuntimeIdentifier,'--self-contained','false','-o',(Join-Path $base 'publish'),'--nologo')
$assets = Get-Content -LiteralPath (Join-Path $base 'obj/project.assets.json') -Raw | ConvertFrom-Json
foreach ($name in $assets.libraries.PSObject.Properties.Name) {
    if ($name -match '^(SocketJack|Silk\.NET(?:\.[^/]+)?|Ultz\.Native\.Assimp|Microsoft\.Web\.WebView2|Assimp|ProjectZ\.(ModelImport|Diagnostics|XamlTools|WebView2))/') { throw "Base restore included optional package: $name" }
}
$basePublish = Join-Path $base 'publish'
$shaderCompiler = Join-Path $basePublish 'ProjectZ.ShaderCompiler'
foreach ($file in Get-ChildItem -LiteralPath $basePublish -Recurse -File) {
    if ($file.Name -match '(?i)assimp|webview|socketjack|ProjectZ\.Diagnostics|XamlCodegen' -or
        ($file.Name -match '(?i)CodeAnalysis' -and $file.DirectoryName -ne $shaderCompiler)) {
        throw "Base publish included optional file: $($file.Name)"
    }
}
foreach ($path in @('ProjectZ.ShaderEditor.dll','ProjectZ.ShaderEditor.Worker.runtimeconfig.json','ProjectZ.ShaderCompiler/mgfxc.dll',"ProjectZ.ShaderCompiler/windows-$architecture/dxcompiler.dll")) {
    if (!(Test-Path -LiteralPath (Join-Path $basePublish $path) -PathType Leaf)) { throw "Base publish is missing $path." }
}
$compilerArchitectures = @(Get-ChildItem -LiteralPath $shaderCompiler -Directory -Filter 'windows-*')
if ($compilerArchitectures.Count -ne 1 -or $compilerArchitectures[0].Name -ne "windows-$architecture") {
    throw "Base publish must include only the $architecture DXC payload."
}
$native = @(Get-ChildItem -LiteralPath (Join-Path $base 'publish') -Recurse -Filter 'mgruntime.dll')
if ($native.Count -ne 1 -or $native[0].DirectoryName -ne (Join-Path $base 'publish')) { throw 'Publish must contain exactly one native graphics runtime at the application root.' }
$expectedNative = Join-Path $consumerRoot "packages/projectz/$version/tools/native/$RuntimeIdentifier/mgruntime.dll"
if ((Get-FileHash -LiteralPath $native[0].FullName).Hash -ne (Get-FileHash -LiteralPath $expectedNative).Hash) { throw 'Publish selected the upstream graphics runtime instead of the Project-Z build.' }
foreach ($path in @('Consumer.exe','mgruntime.dll','ProjectZDesktopCapture.dll',"ProjectZ.ShaderCompiler/windows-$architecture/dxcompiler.dll")) {
    Assert-WindowsArchitecture (Join-Path $basePublish $path)
}
& (Join-Path $basePublish 'Consumer.exe') (Join-Path $base 'logs') '--native'
if ($LASTEXITCODE -ne 0) { throw "Native runtime and shader check failed on $RuntimeIdentifier." }

$model = New-Consumer 'Model' "<PackageReference Include=`"ProjectZ.ModelImport`" Version=`"[$version]`" />"
Invoke-DotNet @('publish',(Join-Path $model 'Consumer.csproj'),'-c','Release','-r',$RuntimeIdentifier,'--self-contained','true','-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true','-o',(Join-Path $model 'publish'),'--nologo')
$rigFixtures = Join-Path (Split-Path -Parent $PSScriptRoot) 'ModelRig/Fixtures'
& (Join-Path $model 'publish/Consumer.exe') (Join-Path $model 'logs') '--model' $rigFixtures
if ($LASTEXITCODE -ne 0) { throw 'Single-file model importer consumer failed.' }

$browser = New-Consumer 'Browser' "<PackageReference Include=`"ProjectZ.WebView2`" Version=`"[$version]`" />"
'public static class BrowserApi { public static System.Type Host => typeof(ProjectZ.Shared.Html5.Html5EngineHost); }' | Set-Content -LiteralPath (Join-Path $browser 'BrowserApi.cs')
Invoke-DotNet @('build',(Join-Path $browser 'Consumer.csproj'),'-c','Release','-r',$RuntimeIdentifier,'--nologo')

$diagnostics = New-Consumer 'Diagnostics' "<PackageReference Include=`"ProjectZ.Diagnostics`" Version=`"[$version]`" />"
Invoke-DotNet @('publish',(Join-Path $diagnostics 'Consumer.csproj'),'-c','Release','-r',$RuntimeIdentifier,'--self-contained','true','-p:PublishSingleFile=true','-p:IncludeAllContentForSelfExtract=true','-p:EnableCompressionInSingleFile=true','-o',(Join-Path $diagnostics 'publish'),'--nologo')
$observer = Join-Path $diagnostics 'publish/ProjectZ.Diagnostics.exe'
if (!(Test-Path -LiteralPath $observer)) { throw 'Optional observer was not deployed beside the bundled host.' }
Assert-WindowsArchitecture $observer
& (Join-Path $diagnostics 'publish/Consumer.exe') (Join-Path $diagnostics 'logs')
if ($LASTEXITCODE -ne 0) { throw 'Self-contained diagnostics consumer failed.' }
$deadline = [DateTime]::UtcNow.AddSeconds(10)
do {
    $observed = @(Get-ChildItem -LiteralPath (Join-Path $diagnostics 'logs') -Filter '*.observer.log' -ErrorAction SilentlyContinue)
    if ($observed.Count -and (Get-Content -LiteralPath $observed[0].FullName -Raw) -match 'Native observer attached') { break }
    Start-Sleep -Milliseconds 100
} while ([DateTime]::UtcNow -lt $deadline)
if (!$observed.Count -or (Get-Content -LiteralPath $observed[0].FullName -Raw) -notmatch 'Native observer attached') { throw 'Optional observer did not attach to the actual single-file host.' }

$xaml = New-Consumer 'Xaml' "<PackageReference Include=`"ProjectZ.XamlTools`" Version=`"[$version]`" PrivateAssets=`"all`" />"
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../NativeSceneXaml/Program.cs') -Destination (Join-Path $xaml 'Program.cs') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../NativeSceneXaml/View.xaml') -Destination (Join-Path $xaml 'View.xaml')
$taskProjectPath = Join-Path $xaml 'Consumer.csproj'
$taskProjectText = [IO.File]::ReadAllText($taskProjectPath).Replace('</Project>','<ItemGroup><ProjectZSceneXaml Include="View.xaml" /></ItemGroup></Project>')
[IO.File]::WriteAllText($taskProjectPath,$taskProjectText)
Invoke-DotNet @('run','--project',$taskProjectPath,'-c','Release','-r',$RuntimeIdentifier,'--','Native XAML')
$baseBytes = (Get-ChildItem -LiteralPath (Join-Path $base 'publish') -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host "PACKAGE_OK ProjectZ=$version; rid=$RuntimeIdentifier; basePublishBytes=$baseBytes; consumer=$consumerRoot"
