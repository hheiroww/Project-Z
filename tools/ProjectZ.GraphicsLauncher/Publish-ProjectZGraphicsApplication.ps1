[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Project,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$ArtifactsDirectory,
    [string]$Framework,
    [string]$Configuration = 'Release',
    [string[]]$ApplicationProperties = @()
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$projectPath = (Resolve-Path -LiteralPath $Project).Path
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$artifactsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
if ((Test-Path -LiteralPath $outputPath) -and (Get-ChildItem -LiteralPath $outputPath -Force | Select-Object -First 1)) {
    throw "Choose an empty publish directory. Existing files were found at $outputPath."
}

$powerShell = Join-Path $PSHOME 'pwsh.exe'
$appProperties = @("-p:ProjectZPowerShellExecutable=$powerShell")
$appProperties += @($ApplicationProperties | ForEach-Object { "-p:$_" })
$configurationProperty = "-p:Configuration=$Configuration"
if ($Framework) { $appProperties += "-p:TargetFramework=$Framework" }

$appName = (& dotnet msbuild $projectPath -nologo -getProperty:AssemblyName $configurationProperty @appProperties).Trim()
if ([string]::IsNullOrWhiteSpace($appName) -or $appName -notmatch '^[^\\/:*?"<>|\r\n]+$') {
    throw 'MSBuild did not return a valid application filename.'
}

foreach ($backend in 'DirectX12', 'Vulkan') {
    $variantPath = Join-Path $outputPath $backend
    $variantArtifacts = Join-Path $artifactsPath $backend
    $publishArguments = @(
        'publish', $projectPath, '-c', $Configuration, '-r', 'win-x64', '--self-contained', 'false',
        '--artifacts-path', $variantArtifacts, '--output', $variantPath, "-p:ProjectZGraphicsBackend=$backend"
    )
    & dotnet @publishArguments @appProperties
    $entryPoint = Join-Path $variantPath ($appName + '.exe')
    if (!(Test-Path -LiteralPath $entryPoint -PathType Leaf)) {
        throw "The $backend application entry point was not produced at $entryPoint."
    }
}

$launcher = Join-Path $PSScriptRoot 'ProjectZ.GraphicsLauncher.csproj'
$launcherArtifacts = Join-Path $artifactsPath 'Launcher'
$launcherArguments = @(
    'publish', $launcher, '-c', $Configuration, '-r', 'win-x64', '--self-contained', 'true',
    '--artifacts-path', $launcherArtifacts, '--output', $outputPath,
    "-p:AssemblyName=$appName", '-p:PublishSingleFile=true', '-p:PublishTrimmed=true', '-p:DebugType=None'
)
& dotnet @launcherArguments
Write-Output (Join-Path $outputPath ($appName + '.exe'))