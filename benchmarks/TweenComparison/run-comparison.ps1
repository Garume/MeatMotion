param([string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe",
      [string]$Results,
      [switch]$Standalone,
      [ValidateSet("Empty","Bound64000","UpdateFirst","HoldFirst")][string]$FrameProbe)
$ErrorActionPreference = "Stop"
$platform = if ($Standalone) { "StandaloneWindows64" } else { "PlayMode" }
$testFilter = if ($FrameProbe) { "MeatMotionDiagnostics.FrameCostProbe.$FrameProbe" } else { "TweenPerformance" }
if (!$Results) {
    $Results = Join-Path $PSScriptRoot ".local/runs/$platform"
    if ($FrameProbe) { $Results = Join-Path $Results $FrameProbe }
}
$Results = [IO.Path]::GetFullPath($Results)
New-Item -ItemType Directory -Force -Path $Results, (Join-Path $PSScriptRoot "Logs") | Out-Null
$xml = Join-Path $Results "tests.xml"
$log = Join-Path $PSScriptRoot "Logs\tests.log"
$playerArgs = ""
if ($Standalone) {
    $buildDir = Join-Path $PSScriptRoot "Build/Tests"
    $playerArgs = " -localTestPlayer -buildPlayerPath `"$buildDir`""
}
$start = [datetime]::UtcNow
$p = Start-Process $Editor -WindowStyle Hidden -ArgumentList "-batchmode -nographics -projectPath `"$PSScriptRoot`" -runTests -testPlatform $platform$playerArgs -testFilter $testFilter -testResults `"$xml`" -logFile `"$log`"" -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Unity tests failed ($($p.ExitCode)). See $log" }
$run = ([xml](Get-Content $xml -Raw)).'test-run'
$performance = Get-Item -LiteralPath (Join-Path $Results "PerformanceTestResults.json")
if ($performance.LastWriteTimeUtc -lt $start) { throw "Unity did not produce new benchmark samples in $Results" }
if ($FrameProbe) {
    $data = (Get-Content -Raw $performance.FullName | ConvertFrom-Json).Results
    if ($run.total -ne 1 -or $run.passed -ne 1 -or $data.Count -ne 1 -or $data[0].Name -ne $testFilter) {
        throw "Incomplete frame probe. See $xml"
    }
    $markers = switch ($FrameProbe) {
        "UpdateFirst" { "Window1.Update","Window2.Hold","Window3.Hold","Window4.Update" }
        "HoldFirst"   { "Window1.Hold","Window2.Update","Window3.Update","Window4.Hold" }
        default       { "FrameTime","PlayerLoop","MeatMotion.Update","TimeUpdate.WaitForLastPresentationAndUpdateTime" }
    }
    $timings = foreach ($marker in $markers) {
        $groups = @($data[0].SampleGroups | Where-Object Name -eq $marker)
        if ($groups.Count -ne 1 -or $groups[0].Samples.Count -ne 600) { throw "Incomplete $marker in $Results" }
        $group = $groups[0]
        $expectedUnit = if ($marker -eq "FrameTime" -or $marker -like "Window*") { 2 } else { 0 } # milliseconds / nanoseconds
        if ($group.Unit -ne $expectedUnit) { throw "Unexpected timing unit for $marker in $Results" }
        $scale = if ($expectedUnit -eq 2) { 1 } else { 1000000 }
        [double[]]$samples = $group.Samples
        [Array]::Sort($samples)
        [pscustomobject]@{
            marker = $marker
            median_ms = (($samples[299] + $samples[300]) / (2 * $scale)).ToString("0.0000")
            p95_ms = ($samples[569] / $scale).ToString("0.0000")
        }
    }
    $timings | Format-Table -AutoSize
    Write-Output "$FrameProbe passed. Results in $Results."
    return
}
$unpassed = @($run.SelectNodes('.//test-case[@result!="Passed"]'))
$expectedSkip = $unpassed.Count -eq 1 -and $unpassed[0].fullname -eq "TweenPerformance.GlyphCases.MyMotion_Update" -and
    $unpassed[0].result -eq "Skipped" -and $unpassed[0].InnerText -like "*Maximum uploaded vertex error*"
$allPassed = $run.result -eq "Passed" -and $unpassed.Count -eq 0
if ([int]$run.total -lt 200 -or [int]$run.failed -ne 0 -or !($allPassed -or $expectedSkip)) { throw "Incomplete test run. See $xml" }
& "$PSScriptRoot/summarize-updates.ps1" -Results $Results -RequireTypedCases -RequireSchedulerCases -RequireStringCases -RequireHandleCases -RequireComponentCases -RequireGlyphCases -RequireCurveCases -RequireDebuggerCases -RequireJobCases -RequireIntegrationCases -RequireRenderCases -RequireChurnCases
Write-Output "$($run.passed) tests passed, $($run.skipped) skipped. Results in $Results."


