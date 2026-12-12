param(
    [string]$SourceRoot,
    [string]$BuildRoot,
    [string]$OutputDirectory,
    [ValidateSet('x64','arm64')][string]$Architecture = 'x64',
    [switch]$Tests
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if(-not $SourceRoot) { $SourceRoot = Join-Path $repo 'artifacts\NativeRuntime\MonoGame' }
if(-not $BuildRoot) {
    $BuildRoot = Join-Path $repo $(if($Architecture -eq 'arm64') { 'artifacts\NativeRuntime\build-arm64' } else { 'artifacts\NativeRuntime\build' })
}
$defaultOutput = $PSScriptRoot
if($Architecture -eq 'arm64') { $defaultOutput = Split-Path $BuildRoot -Parent }
if(-not $OutputDirectory) { $OutputDirectory = Join-Path $defaultOutput "win-$Architecture" }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$commit = '5e9fe9b100ffa67026dff97cc8adffae1414534e'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$compilerComponent = if($Architecture -eq 'arm64') { 'Microsoft.VisualStudio.Component.VC.Tools.ARM64' } else { 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64' }
$vs = @(& $vswhere -latest -prerelease -products '*' -requires $compilerComponent Microsoft.VisualStudio.Component.VC.CMake.Project -format json | ConvertFrom-Json)[0]
if(-not $vs) { throw "Visual Studio $Architecture C++ build tools and CMake are required." }
$cmake = Join-Path $vs.installationPath 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$generator = if([version]$vs.installationVersion -ge [version]'18.0') { 'Visual Studio 18 2026' } else { 'Visual Studio 17 2022' }
$platform = if($Architecture -eq 'arm64') { 'ARM64' } else { 'x64' }
function Check-NativeBuild([string]$step) { if($LASTEXITCODE -ne 0) { throw "$step failed ($LASTEXITCODE)." } }
if(-not (Test-Path (Join-Path $SourceRoot '.git'))) {
    New-Item -ItemType Directory (Split-Path $SourceRoot) -Force | Out-Null
    git clone --depth 1 --branch v3.8.5.1 https://github.com/MonoGame/MonoGame.git $SourceRoot
    Check-NativeBuild 'MonoGame source checkout'
}
if((git -C $SourceRoot rev-parse HEAD) -ne $commit) { throw 'Unexpected upstream MonoGame commit.' }
git -C $SourceRoot submodule update --init --depth 1 native/monogame/external/sdl2 external/stb
Check-NativeBuild 'MonoGame dependencies'
git -C (Join-Path $SourceRoot 'native\monogame\external\sdl2') submodule update --init --depth 1 sdl
Check-NativeBuild 'SDL source'
foreach ($patchName in 'GpuFence.patch', 'WindowGraphicsFlags.patch') {
    $patch = Join-Path $PSScriptRoot $patchName
    git -C $SourceRoot apply --reverse --check --ignore-space-change $patch 2>$null
    if($LASTEXITCODE -ne 0) {
        git -C $SourceRoot apply --check --ignore-space-change $patch
        Check-NativeBuild "$patchName validation"
        git -C $SourceRoot apply --ignore-space-change $patch
        Check-NativeBuild "$patchName application"
    }
}
Push-Location $repo
try {
    dotnet tool restore
    Check-NativeBuild 'Pinned shader compiler restore'
    $globalPackages = (& dotnet nuget locals global-packages --list | Select-Object -Last 1) -replace '^[^:]+:\s*', ''
    Check-NativeBuild 'Locate shader compiler package cache'
} finally { Pop-Location }
$toolManifest = Get-Content -LiteralPath (Join-Path $repo '.config\dotnet-tools.json') -Raw | ConvertFrom-Json
$toolVersion = $toolManifest.tools.'dotnet-mgfxc'.version
$toolDirectory = Join-Path $globalPackages "dotnet-mgfxc\$toolVersion\tools"
$shaderCompiler = Get-ChildItem -LiteralPath $toolDirectory -Recurse -Filter 'mgfxc.dll' | Select-Object -First 1
if (!$shaderCompiler) { throw 'The pinned shader compiler was not found.' }
$shaderDirectory = Join-Path $SourceRoot 'MonoGame.Framework\Platform\Graphics\Effect\Resources'
Push-Location -LiteralPath $shaderDirectory
try {
    foreach($effect in Get-ChildItem -LiteralPath $shaderDirectory -Filter '*.fx') {
        $output = Join-Path $SourceRoot ('native\monogame\directx12\'+$effect.BaseName+'.dx12.mgfxo.h')
        # MGFX embeds this argument verbatim in the compiled shader.
        dotnet $shaderCompiler.FullName $effect.Name $output /Profile:DirectX_12
        Check-NativeBuild 'Native shader compilation'
    }
} finally { Pop-Location }
& $cmake -S $PSScriptRoot -B $BuildRoot -G $generator -A $platform "-DCMAKE_GENERATOR_INSTANCE=$($vs.installationPath)" "-DMONOGAME_SOURCE=$SourceRoot" "-DPROJECTZ_NATIVE_TESTS=$($Tests.IsPresent)"
Check-NativeBuild 'Native configuration'
& $cmake --build $BuildRoot --config Release --parallel 8
Check-NativeBuild 'Native compilation'
if($Tests) {
    $previousDisabledDrivers = $env:VK_LOADER_DRIVERS_DISABLE
    try {
        $env:VK_LOADER_DRIVERS_DISABLE = '*'
        & (Join-Path $BuildRoot 'Release\ProjectZFenceWait.exe')
        Check-NativeBuild 'DX12 window and GPU fence tests'
    } finally {
        $env:VK_LOADER_DRIVERS_DISABLE = $previousDisabledDrivers
    }
}
New-Item -ItemType Directory $OutputDirectory -Force | Out-Null
Copy-Item (Join-Path $BuildRoot 'Release\mgruntime.dll') $OutputDirectory -Force
Copy-Item (Join-Path $BuildRoot 'Release\mgruntime.pdb') $OutputDirectory -Force
$hash = (Get-FileHash (Join-Path $OutputDirectory 'mgruntime.dll')).Hash
[ordered]@{version='3.8.5.1-projectz.2';upstreamCommit=$commit;sha256=$hash} | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'runtime.json') -Encoding utf8
Write-Output "Built Project-Z native DX12 runtime ($Architecture); SHA256=$hash"
