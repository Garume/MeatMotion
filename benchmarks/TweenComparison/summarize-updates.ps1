param([Parameter(Mandatory)][string]$Results, [switch]$RequireTypedCases, [switch]$RequireSchedulerCases, [switch]$RequireStringCases, [switch]$RequireHandleCases, [switch]$RequireComponentCases, [switch]$RequireGlyphCases, [switch]$RequireCurveCases, [switch]$RequireDebuggerCases, [switch]$RequireJobCases, [switch]$RequireIntegrationCases, [switch]$RequireRenderCases, [switch]$RequireChurnCases)
$ErrorActionPreference = "Stop"
$json = Join-Path $Results "PerformanceTestResults.json"
$tests = (Get-Content -LiteralPath $json -Raw | ConvertFrom-Json).Results
$rows = foreach ($test in $tests) {
    $glyph = $test.Name -like "TweenPerformance.GlyphCases.*"
    if ($glyph) {
        $errorGroup = @($test.SampleGroups | Where-Object Name -eq "Max uploaded vertex error")
        if ($errorGroup.Count -ne 1 -or $errorGroup[0].Samples.Count -ne 1) { throw "Missing geometry check for $($test.Name)" }
        if ([double]$errorGroup[0].Samples[0] -ge 0.002) {
            if ($test.Name -ne "TweenPerformance.GlyphCases.MyMotion_Update") { throw "Geometry mismatch for $($test.Name)" }
            continue
        }
    }
    foreach ($group in $test.SampleGroups) {
        $updates = 1
        if ($group.Name -eq "FrameTime") {
            $expected = 600
            $kind = "frame"
        } elseif ($test.Name -like "TweenPerformance.CollectionCases.SampleCurves64000*") {
            $expected = 25
            $kind = "64000 curve evaluations"
        } elseif ($test.Name -eq "TweenPerformance.UpdateJobCases.Sample64000MixedClocks") {
            $expected = 25
            $kind = "64000 native job samples"
        } elseif ($test.Name -like "TweenPerformance.ChurnCases.ReplaceOnePercent*") {
            $expected = 25
            $kind = "640 replace and 64000 update"
        } elseif ($test.Name -like "TweenPerformance.DebuggerCases.TrackedLifecycle1024*") {
            $expected = 25
            $kind = "1024 tracked lifecycles"
        } elseif ($test.Name -like "TweenPerformance.IntegrationCases.UniTaskLifecycle1024*") {
            $expected = 25
            $kind = "1024 UniTask lifecycles"
        } elseif ($test.Name -like "TweenPerformance.HandleCases.ValueTaskLifecycle1024*") {
            $expected = 25
            $kind = "1024 wait lifecycles"
        } elseif ($test.Name -eq "TweenPerformance.FloatTickCost.ReserveWorld" -and $group.Name -eq "Reserve.Time") {
            $expected = 5
            $kind = "reserve 64000 slots"
        } elseif (($test.Name -like "TweenPerformance.FloatTickCost.*" -and $group.Name -in "World.Tick","Direct.Write") -or
                  $test.Name -like "TweenPerformance.CollectionCases.BoundWeighted64000*" -or
                  $test.Name -like "TweenPerformance.SchedulerCases.ManualFloat64000*" -or
                  $test.Name -like "TweenPerformance.ComponentBindingCases.SpriteAlpha1024*" -or
                  $test.Name -like "TweenPerformance.RenderPackageCases.VolumeWeights1024*" -or
                  $test.Name -like "TweenPerformance.StringCases.Update1024*" -or
                  $test.Name -like "TweenPerformance.StringCases.ChangingText512*" -or
                  $test.Name -like "TweenPerformance.UITextCases.SetTMPText256*" -or
                  $test.Name -like "TweenPerformance.LoopParityTests.DelayedYoyo64000*" -or
                  $test.Name -like "TweenPerformance.VibrationCases.Update4096*") {
            # These Measure.Method cases explicitly time eight updates per measurement.
            $expected = 25
            $updates = 8
            $kind = "manual update"
        } else {
            continue
        }
        if ($group.Unit -ne 2 -or $group.Samples.Count -ne $expected) {
            throw "Unexpected unit or sample count for $($test.Name) / $($group.Name) in $json"
        }
        [double[]]$samples = $group.Samples
        [Array]::Sort($samples)
        $count = $samples.Length
        $middle = [int][Math]::Floor($count / 2)
        $median = if ($count % 2) { $samples[$middle] } else { ($samples[$middle-1] + $samples[$middle]) / 2 }
        [pscustomobject]@{
            test = $test.Name.Substring("TweenPerformance.".Length)
            measurement = $kind
            samples = $count
            updates_per_sample = $updates
            median_ms = [Math]::Round($median / $updates, 6)
            p95_ms = [Math]::Round($samples[[int][Math]::Ceiling(0.95 * $count)-1] / $updates, 6)
        }
    }
}
$allLibraries = "MeatMotion","LitMotion","MyMotion","PrimeTween","DOTween","LeanTween","UnityTweens"
foreach ($case in "FloatCases","PositionCases") {
    foreach ($library in $allLibraries) {
        if ($rows.test -notcontains "${case}.${library}_Update") { throw "Missing $case / $library in $json" }
    }
}
# LeanTween and Unity Tweens cannot express the sequence.
foreach ($library in "MeatMotion","LitMotion","MyMotion","PrimeTween","DOTween") {
    if ($rows.test -notcontains "SequenceCases.${library}_Update") { throw "Missing SequenceCases / $library in $json" }
}
if ($RequireSchedulerCases) {
    foreach ($reference in "False","True") {
        if ($rows.test -notcontains "SchedulerCases.ManualFloat64000($reference)") { throw "Missing manual float scheduler / $reference in $json" }
    }
}
if ($RequireChurnCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        foreach ($stride in 1,997) {
            if ($rows.test -notcontains "ChurnCases.ReplaceOnePercent($library,$stride)") { throw "Missing churn / $library / $stride" }
        }
    }
}
if ($RequireRenderCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "RenderPackageCases.VolumeWeights1024($library)") { throw "Missing volume updates / $library" }
    }
}
if ($RequireIntegrationCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "IntegrationCases.UniTaskLifecycle1024($library)") { throw "Missing UniTask lifecycle / $library" }
    }
}
if ($RequireJobCases -and $rows.test -notcontains "UpdateJobCases.Sample64000MixedClocks") { throw "Missing parallel update job" }
if ($RequireDebuggerCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        foreach ($inspect in "False","True") {
            if ($rows.test -notcontains "DebuggerCases.TrackedLifecycle1024($library,$inspect)") { throw "Missing tracked lifecycle / $library / $inspect" }
        }
    }
}
if ($RequireCurveCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "CollectionCases.BoundWeighted64000($library)") { throw "Missing bound weighted curve / $library" }
    }
    foreach ($weighted in "False","True") {
        foreach ($library in "MeatMotion","LitMotion","MyMotion") {
            if ($rows.test -notcontains "CollectionCases.SampleCurves64000($weighted,$library)") { throw "Missing curve $weighted / $library" }
        }
    }
}
if ($RequireGlyphCases) {
    $xml = [xml](Get-Content (Join-Path $Results "tests.xml") -Raw)
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        foreach ($workload in "Update","ChangingText") {
            $name = "GlyphCases.${library}_$workload"
            $case = $xml.SelectSingleNode("//test-case[@fullname='TweenPerformance.$name']")
            if ($name -eq "GlyphCases.MyMotion_Update" -and $case.result -eq "Skipped" -and
                $case.InnerText -like "*Maximum uploaded vertex error*") {
                if ($rows.test -contains $name) { throw "Skipped geometry case has a timing row: $name" }
            } elseif ($case.result -ne "Passed" -or $rows.test -notcontains $name) { throw "Missing verified geometry / $name" }
        }
    }
}
if ($RequireComponentCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "ComponentBindingCases.SpriteAlpha1024($library)") { throw "Missing SpriteRenderer alpha / $library in $json" }
    }
}
if ($RequireHandleCases) {
    foreach ($library in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "HandleCases.ValueTaskLifecycle1024($library)") { throw "Missing ValueTask lifecycle / $library in $json" }
    }
}
if ($RequireStringCases) {
    foreach ($reference in "MeatMotion","LitMotion","MyMotion") {
        if ($rows.test -notcontains "UITextCases.SetTMPText256($reference)") { throw "Missing TMP text setter / $reference in $json" }
        foreach ($rich in "False","True") {
            foreach ($japanese in "False","True") {
                if ($rows.test -notcontains "StringCases.ChangingText512($rich,$japanese,$reference)") { throw "Missing changing text $rich / $japanese / $reference in $json" }
            }
        }
        foreach ($mode in 0..2) {
            if ($rows.test -notcontains "StringCases.Update1024($mode,$reference)") { throw "Missing string update $mode / $reference in $json" }
        }
    }
}
if ($RequireTypedCases) {
    foreach ($library in $allLibraries) {
        foreach ($variant in "Update","Varied") {
            if ($rows.test -notcontains "VectorPropertyCases.${library}_$variant") { throw "Missing Vector3 $library / $variant in $json" }
        }
    }
    foreach ($mode in 0..2) {
        foreach ($reference in "False","True") {
            if ($rows.test -notcontains "VibrationCases.Update4096($mode,$reference)") { throw "Missing vibration $mode / $reference in $json" }
        }
    }
}
$csvOptions = @{}
if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions.NoTypeInformation = $true }
$rows | Export-Csv -LiteralPath (Join-Path $Results "update-summary.csv") @csvOptions
$rows | Where-Object test -like "FloatCases.*" | Format-Table test,median_ms,p95_ms,samples -AutoSize
