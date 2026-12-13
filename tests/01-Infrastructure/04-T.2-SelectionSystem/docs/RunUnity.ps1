param(
    [Parameter(Mandatory)][string]$UnityVersion,
    [Parameter(Mandatory)][string]$TestFrameworkPackage,
    [Parameter(Mandatory)][string]$NUnitPackage,
    [string]$UnityEditors = 'C:/Program Files/Unity/Hub/Editor',
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
if ($UnityVersion -notmatch '^\d+\.\d+\.\d+[a-z]\d+$') { throw 'Invalid Unity version.' }
$workspace = [IO.Path]::GetFullPath((Join-Path $root "tests/bin/SelectionUnity/$UnityVersion"))
$assets = Join-Path $workspace 'Assets/Verification'
$encoding = [Text.UTF8Encoding]::new($false)

function Write-Text([string]$path, [string]$content) {
    [IO.Directory]::CreateDirectory((Split-Path -Parent $path)) | Out-Null
    [IO.File]::WriteAllText($path, $content.Replace("`r`n", "`n") + "`n", $encoding)
}

# This subtree is generated exclusively by this runner. Keep the isolated project's import cache.
if (Test-Path -LiteralPath $assets) {
    $resolved = (Resolve-Path -LiteralPath $assets).Path
    if (-not $resolved.StartsWith($workspace + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'The generated path escaped its workspace.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
[IO.Directory]::CreateDirectory($assets) | Out-Null

$modules = @('04-T-SpatialSystem', '04-T.2-SelectionSystem', '01-T.1-Math')
foreach ($module in $modules) {
    $source = Join-Path $root "src/01-Infrastructure/$module"
    foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.cs' -Recurse) {
        $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
        Write-Text (Join-Path $assets "Runtime/$module/$relative") ([IO.File]::ReadAllText($file.FullName).TrimEnd())
    }
}
foreach ($relative in @('02-O.1-Objects/Transform2D.cs', '02-O.1-Objects/Transform3D.cs',
    '03-M.2-ExceptionHandler/ExceptionHandler.cs')) {
    $content = [IO.File]::ReadAllText((Join-Path $root "src/01-Infrastructure/$relative")).TrimEnd()
    Write-Text (Join-Path $assets "Runtime/$relative") $content
}
foreach ($module in @('04-T-SpatialSystem', '04-T.2-SelectionSystem')) {
    $source = Join-Path $root "tests/01-Infrastructure/$module/Unity"
    foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.cs') {
        Write-Text (Join-Path $assets "Tests/$module/$($file.Name)") ([IO.File]::ReadAllText($file.FullName).TrimEnd())
    }
}
foreach ($dimension in @('2D', '3D')) {
    $file = Join-Path $root "tests/01-Infrastructure/04-T-SpatialSystem/SpatialTestEvents$dimension.cs"
    Write-Text (Join-Path $assets "Tests/SpatialTestEvents$dimension.cs") ([IO.File]::ReadAllText($file).TrimEnd())
}
Write-Text (Join-Path $assets 'Verification.asmdef') (@{
    name = 'UniEngine.SpatialSelection.PlayModeTests'; optionalUnityReferences = @('TestAssemblies')
} | ConvertTo-Json)

foreach ($package in @($TestFrameworkPackage, $NUnitPackage)) {
    $metadata = Get-Content -LiteralPath (Join-Path $package 'package.json') -Raw | ConvertFrom-Json
    $destination = Join-Path $workspace "Packages/$($metadata.name)"
    if (-not (Test-Path -LiteralPath $destination)) {
        [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
        Copy-Item -LiteralPath $package -Destination $destination -Recurse
    }
}
$dependencies = @{}
foreach ($name in @('physics', 'physics2d', 'terrain', 'terrainphysics', 'vehicles', 'imgui',
    'uielements', 'jsonserialize')) {
    $dependencies["com.unity.modules.$name"] = '1.0.0'
}
Write-Text (Join-Path $workspace 'Packages/manifest.json') (@{ dependencies = $dependencies } | ConvertTo-Json)
Write-Text (Join-Path $workspace 'ProjectSettings/ProjectVersion.txt') "m_EditorVersion: $UnityVersion"
if ($PrepareOnly) { Write-Output $workspace; exit }

$editor = Join-Path $UnityEditors "$UnityVersion/Editor/Unity.exe"
$results = Join-Path $workspace 'results.xml'
$log = Join-Path $workspace 'editor.log'
if (Test-Path -LiteralPath $results) { Remove-Item -LiteralPath $results }
$arguments = @('-batchmode', '-nographics', '-projectPath', ('"' + $workspace + '"'), '-runTests',
    '-testPlatform', 'PlayMode', '-assemblyNames', 'UniEngine.SpatialSelection.PlayModeTests',
    '-testResults', ('"' + $results + '"'), '-logFile', ('"' + $log + '"'))
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
Write-Output "Unity $UnityVersion PID=$($process.Id) project=$workspace"
$process.WaitForExit()
if (-not (Test-Path -LiteralPath $results)) { throw "Unity produced no test results. Inspect $log" }
[xml]$report = Get-Content -LiteralPath $results -Raw
$run = $report.'test-run'
Write-Output ("result=$($run.result) passed=$($run.passed) failed=$($run.failed) " +
    "skipped=$($run.skipped) duration=$($run.duration)")
if ($run.result -ne 'Passed') { exit 1 }
