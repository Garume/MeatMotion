param(
    [string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe",
    [string]$Results = (Join-Path $PSScriptRoot ".local/runs/compatibility/upstream-6.3")
)
$ErrorActionPreference = "Stop"
$Results = [IO.Path]::GetFullPath($Results)
$reference = @(Get-ChildItem (Join-Path $PSScriptRoot "Library/PackageCache") -Directory -Filter "com.annulusgames.lit-motion@*")
if ($reference.Count -ne 1) { throw "Open TweenComparison once to resolve its pinned LitMotion dependency." }
$reference = $reference[0].FullName
$project = Join-Path ([IO.Path]::GetTempPath()) ("MeatMotion-upstream-" + [Guid]::NewGuid().ToString("N"))
$core = (Resolve-Path "$PSScriptRoot/../../src/MeatMotion/Assets/MeatMotion").Path.Replace('\','/')
New-Item -ItemType Directory -Force -Path "$project/Assets/Editor","$project/Packages","$project/ProjectSettings",$Results | Out-Null
Copy-Item "$PSScriptRoot/../../src/MeatMotion/ProjectSettings/ProjectVersion.txt" "$project/ProjectSettings"
$comparison = Get-Content "$PSScriptRoot/Packages/manifest.json" -Raw | ConvertFrom-Json
$dependencies = [ordered]@{
    'com.garume.meat-motion' = "file:$core"
    'com.cysharp.unitask' = $comparison.dependencies.'com.cysharp.unitask'
    'com.neuecc.unirx' = $comparison.dependencies.'com.neuecc.unirx'
    'org.nuget.r3' = $comparison.dependencies.'org.nuget.r3'
    'com.unity.ugui' = '2.0.0'
    'com.unity.test-framework' = '1.6.0'
}
foreach ($module in 'imgui','uielements','audio','physics','physics2d','animation','particlesystem','director','unitywebrequestwww') {
    $dependencies["com.unity.modules.$module"] = '1.0.0'
}
$manifest = @{ dependencies = $dependencies; scopedRegistries = @($comparison.scopedRegistries | Where-Object name -eq OpenUPM) }
$manifest | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 "$project/Packages/manifest.json"
foreach ($suite in 'Runtime','Editor') {
    $source = "$reference/Tests/$suite"
    $target = "$project/Assets/UpstreamCompatibility/$suite"
    New-Item $target -ItemType Directory -Force | Out-Null
    foreach ($test in Get-ChildItem $source -Filter '*.cs') {
        $code = [IO.File]::ReadAllText($test.FullName) -creplace '\bLitMotion\.', 'MeatMotion.'
        $code = $code -creplace '\bLMotion\b', 'MMotion'
        # The reuse fixture checks the disposable, single-use generic builder.
        if ($test.Name -eq 'PreserveTest.cs') {
            $code = $code.Replace('using var builder = MMotion.Create(0f, 1f, 0.1f);', 'using var builder = MMotion.Create(0f, 1f, 0.1f).AsMotionBuilder();')
        }
        # These test-local helpers accept only generic builders. Use the public float overloads directly.
        if ($test.Name -eq 'ExternalExtensions.cs') {
            $code = $code.Replace('#if LITMOTION_TEST_R3', "#if LITMOTION_TEST_R3`n        public static R3.Observable<float> ToR3Observable(this FloatMotionBuilder builder) => R3MotionExtensions.ToObservable(builder);")
            $code = $code.Replace('#if LITMOTION_TEST_UNIRX', "#if LITMOTION_TEST_UNIRX`n        public static System.IObservable<float> ToRxObservable(this FloatMotionBuilder builder) => UniRxMotionExtensions.ToObservable(builder);")
        }
        $code = $code -creplace '\bLitMotionR3Extensions\b', 'R3MotionExtensions'
        $code = $code -creplace '\bLitMotionUniRxExtensions\b', 'UniRxMotionExtensions'
        [IO.File]::WriteAllText("$target/$($test.Name)",$code)
    }
    $asm = Get-Content (Get-ChildItem $source -Filter '*.asmdef').FullName -Raw | ConvertFrom-Json
    $asm.name = $asm.name.Replace('LitMotion.', 'MeatMotion.')
    $asm.rootNamespace = $asm.rootNamespace.Replace('LitMotion.', 'MeatMotion.')
    $asm.references = @($asm.references | ForEach-Object {
        switch ($_) {
            'LitMotion' { 'MeatMotion' }
            'LitMotion.Extensions' { 'MeatMotion.UI' }
            'LitMotion.Editor' { 'MeatMotion.Editor' }
            default { $_ }
        }
    })
    if ($suite -eq 'Runtime') {
        $asm.references += @('MeatMotion.Integrations.R3','MeatMotion.Integrations.UniRx','MeatMotion.Integrations.UniTask')
        foreach ($define in $asm.versionDefines) { if ($define.name -eq 'com.cysharp.r3') { $define.name = 'org.nuget.r3' } }
        # Upstream uses this internal allocator fixture in one rewind/disposal test.
        $fixture = [IO.File]::ReadAllText("$reference/Runtime/Internal/RewindableAllocatorFactory.cs")
        [IO.File]::WriteAllText("$target/RewindableAllocatorFactory.cs",$fixture.Replace('namespace LitMotion','namespace MeatMotion.Tests.Runtime'))
    }
    $asm | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 "$target/$($asm.name).asmdef"
}
foreach ($mode in 'EditMode','PlayMode') {
    $suite = if ($mode -eq 'EditMode') { 'Editor' } else { 'Runtime' }
    $result = Join-Path $project "$mode.xml"
    $log = Join-Path $project "$mode.log"
    $argsLine = "-batchmode -nographics -projectPath `"$project`" -runTests -testPlatform $mode -testFilter MeatMotion.Tests.$suite -testResults `"$result`" -logFile `"$log`""
    $process = Start-Process $Editor -ArgumentList $argsLine -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if (!(Test-Path $result)) { throw "Unity produced no $mode results. See $log" }
    $xml = [xml]([IO.File]::ReadAllText($result))
    # Keep assertions and failures. The upstream suite prints per-frame values in passing tests.
    foreach ($output in @($xml.SelectNodes('//output'))) { [void]$output.ParentNode.RemoveChild($output) }
    $xml.Save((Join-Path $Results "$mode.xml"))
    $run = $xml.'test-run'
    $expected = if ($mode -eq 'EditMode') { 2 } else { 147 }
    if ($process.ExitCode -ne 0 -or $run.result -ne 'Passed' -or [int]$run.passed -lt $expected -or [int]$run.skipped -ne 0) {
        throw "$mode had $($run.passed) passed, $($run.failed) failed and $($run.skipped) skipped. See $result"
    }
    Write-Output "$mode passed $($run.passed) tests."
}
