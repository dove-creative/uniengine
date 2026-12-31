param(
    [Parameter(Mandatory)][string]$UnityVersion,
    [Parameter(Mandatory)][string]$TestFrameworkPackage,
    [Parameter(Mandatory)][string]$NUnitPackage,
    [string]$UnityEditors = 'C:/Program Files/Unity/Hub/Editor',
    # Compile the needed UniEngine sources in Unity instead of using the published UniEngine.dll.
    [switch]$CoreSource,
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
if ($UnityVersion -notmatch '^\d+\.\d+\.\d+[a-z]\d+$') { throw 'Invalid Unity version.' }
$workspace = [IO.Path]::GetFullPath((Join-Path $root "tests/bin/SelectionUnity/$UnityVersion"))
$assets = Join-Path $workspace 'Assets/Verification'
$adapter = Join-Path $workspace 'Packages/com.blackthunder.uniengine.unity'
$publish = Join-Path $workspace 'Publish'
$encoding = [Text.UTF8Encoding]::new($false)

function Write-Text([string]$path, [string]$content) {
    [IO.Directory]::CreateDirectory((Split-Path -Parent $path)) | Out-Null
    [IO.File]::WriteAllText($path, $content.Replace("`r`n", "`n") + "`n", $encoding)
}

# These subtrees are generated exclusively by this runner. Keep the isolated project's import cache.
foreach ($generated in @($assets, $adapter, $publish)) {
    if (-not (Test-Path -LiteralPath $generated)) { continue }
    $resolved = (Resolve-Path -LiteralPath $generated).Path
    if (-not $resolved.StartsWith($workspace + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'The generated path escaped its workspace.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
[IO.Directory]::CreateDirectory($assets) | Out-Null

# The adapter package is copied with its metadata, as a consumer receives it.
[IO.Directory]::CreateDirectory((Split-Path -Parent $adapter)) | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'unity') -Destination $adapter -Recurse

$testReferences = @('BlackThunder.UniEngine.Unity')
if ($CoreSource) {
    # The sources form an assembly with the name of the published DLL, so tests keep the same friend access.
    $core = Join-Path $assets 'UniEngine'
    foreach ($module in @('04-T.1-SpatialSystem', '04-T.2-SelectionSystem', '01-T.1-Math')) {
        $source = Join-Path $root "src/01-Infrastructure/$module"
        foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.cs' -Recurse) {
            $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
            Write-Text (Join-Path $core "$module/$relative") ([IO.File]::ReadAllText($file.FullName).TrimEnd())
        }
    }
    foreach ($relative in @('02-O.1-Objects/Transform2D.cs', '02-O.1-Objects/Vector2Int.cs', '02-O.1-Objects/Transform3D.cs',
        '03-M.2-ExceptionHandler/ExceptionHandler.cs')) {
        $content = [IO.File]::ReadAllText((Join-Path $root "src/01-Infrastructure/$relative")).TrimEnd()
        Write-Text (Join-Path $core $relative) $content
    }
    Write-Text (Join-Path $core 'AssemblyInfo.cs') `
        '[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("UniEngine.Tests")]'
    Write-Text (Join-Path $core 'UniEngine.asmdef') (@{ name = 'UniEngine' } | ConvertTo-Json)

    # The copied adapter assemblies reference the source assembly instead of the DLL.
    foreach ($definition in Get-ChildItem -LiteralPath $adapter -Filter '*.asmdef' -Recurse) {
        $content = Get-Content -LiteralPath $definition.FullName -Raw | ConvertFrom-Json
        $content.references = @($content.references) + 'UniEngine'
        $content.precompiledReferences = @()
        Write-Text $definition.FullName ($content | ConvertTo-Json)
    }
    $testReferences += 'UniEngine'
}
else {
    # Unity checks the references of a plugin, so the published dependencies are copied with UniEngine.dll.
    dotnet publish (Join-Path $root 'src/UniEngine.csproj') -c Release -o $publish -nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Publishing UniEngine failed.' }
    $plugins = Join-Path $assets 'Plugins'
    [IO.Directory]::CreateDirectory($plugins) | Out-Null
    Copy-Item -Path (Join-Path $publish '*.dll') -Destination $plugins
}

foreach ($module in @('04-T.1-SpatialSystem', '04-T.2-SelectionSystem')) {
    $source = Join-Path $root "tests/01-Infrastructure/$module/Unity"
    foreach ($file in Get-ChildItem -LiteralPath $source -Filter '*.cs') {
        Write-Text (Join-Path $assets "Tests/$module/$($file.Name)") ([IO.File]::ReadAllText($file.FullName).TrimEnd())
    }
}
foreach ($dimension in @('2D', '3D')) {
    $file = Join-Path $root "tests/01-Infrastructure/04-T.1-SpatialSystem/SpatialTestEvents$dimension.cs"
    Write-Text (Join-Path $assets "Tests/SpatialTestEvents$dimension.cs") ([IO.File]::ReadAllText($file).TrimEnd())
}
# UniEngine grants internal access to UniEngine.Tests, which the shared test events use.
$testDefinition = [ordered]@{
    name = 'UniEngine.Tests'; references = $testReferences; optionalUnityReferences = @('TestAssemblies')
}
if (-not $CoreSource) {
    # A test assembly does not receive auto-referenced plugins, so it names the DLL as the adapter does.
    $testDefinition.overrideReferences = $true
    $testDefinition.precompiledReferences = @('nunit.framework.dll', 'UniEngine.dll')
}
Write-Text (Join-Path $assets 'Verification.asmdef') ($testDefinition | ConvertTo-Json)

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
    '-testPlatform', 'PlayMode', '-assemblyNames', 'UniEngine.Tests',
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
