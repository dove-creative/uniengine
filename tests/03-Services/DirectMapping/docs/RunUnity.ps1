param(
    [Parameter(Mandatory)][string]$UnityVersion,
    [string]$UnityEditors = 'C:/Program Files/Unity/Hub/Editor',
    [string]$TestFramework = '1.4.6',
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
if ($UnityVersion -notmatch '^\d+\.\d+\.\d+[a-z]\d+$') { throw 'Invalid Unity version.' }
$workspace = [IO.Path]::GetFullPath((Join-Path $root "tests/bin/DirectMappingUnity/$UnityVersion"))
$assets = Join-Path $workspace 'Assets/Verification'
$adapter = Join-Path $workspace 'Packages/com.blackthunder.uniengine.unity'
$publish = Join-Path $workspace 'Publish'

# These subtrees come from this script alone. The import cache of the project stays.
foreach ($generated in @($assets, $adapter, $publish)) {
    if (Test-Path -LiteralPath $generated) { Remove-Item -LiteralPath $generated -Recurse -Force }
}
foreach ($folder in @("$assets/Plugins", (Split-Path -Parent $adapter), "$workspace/ProjectSettings")) {
    [IO.Directory]::CreateDirectory($folder) | Out-Null
}

# A copy, as a consumer receives it, because Unity 2022.3 rewrites the .meta files of a linked package.
Copy-Item -LiteralPath (Join-Path $root 'unity') -Destination $adapter -Recurse
dotnet publish (Join-Path $root 'src/UniEngine.csproj') -c Release -o $publish -nologo -v q | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Publishing UniEngine failed.' }
Copy-Item -Path (Join-Path $publish '*.dll') -Destination "$assets/Plugins"
Copy-Item -Path (Join-Path $PSScriptRoot '../Unity/*') -Destination $assets -Recurse

[ordered]@{
    name = 'UniEngine.Tests'; references = @('BlackThunder.UniEngine.Unity')
    optionalUnityReferences = @('TestAssemblies'); overrideReferences = $true
    precompiledReferences = @('nunit.framework.dll', 'UniEngine.dll')
} | ConvertTo-Json | Set-Content -LiteralPath "$assets/Verification.asmdef"
$dependencies = @{ 'com.unity.test-framework' = $TestFramework }
foreach ($name in @('physics', 'physics2d', 'terrain', 'terrainphysics', 'imgui', 'uielements', 'jsonserialize',
    'imageconversion')) {
    $dependencies["com.unity.modules.$name"] = '1.0.0'
}
@{ dependencies = $dependencies } | ConvertTo-Json | Set-Content -LiteralPath "$workspace/Packages/manifest.json"
"m_EditorVersion: $UnityVersion" | Set-Content -LiteralPath "$workspace/ProjectSettings/ProjectVersion.txt"
if ($PrepareOnly) { Write-Output $workspace; exit }

$results = Join-Path $workspace 'results.xml'
$log = Join-Path $workspace 'editor.log'
if (Test-Path -LiteralPath $results) { Remove-Item -LiteralPath $results }
$arguments = @('-batchmode', '-nographics', '-projectPath', "`"$workspace`"", '-runTests', '-testPlatform', 'PlayMode',
    '-assemblyNames', 'UniEngine.Tests', '-testResults', "`"$results`"", '-logFile', "`"$log`"")
$process = Start-Process -FilePath (Join-Path $UnityEditors "$UnityVersion/Editor/Unity.exe") `
    -ArgumentList $arguments -WindowStyle Hidden -PassThru
Write-Output "Unity $UnityVersion PID=$($process.Id) project=$workspace"
$process.WaitForExit()
if (-not (Test-Path -LiteralPath $results)) { throw "Unity produced no test results. Inspect $log" }
[xml]$report = Get-Content -LiteralPath $results -Raw
$run = $report.'test-run'
Write-Output "result=$($run.result) passed=$($run.passed) failed=$($run.failed) skipped=$($run.skipped)"
$report.SelectNodes("//test-case[@result='Failed']") |
    ForEach-Object { Write-Output "$($_.name): $($_.failure.message.'#cdata-section')" }
if ($run.result -ne 'Passed') { exit 1 }
