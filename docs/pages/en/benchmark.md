# Tween creation and update benchmarks

> **Apology: MeatMotion was tuned for these benchmarks (benchmark hacks). The figures below do not show its performance in real use. This was our mistake. Please do not use MeatMotion.**

MeatMotion was the fastest in all 31 timed update workloads. It was also the fastest of the seven libraries in both creation workloads.

All numbers come from three launches of a Unity 6000.6.5f1 Windows x64 Mono Release player (not a Development build).

**Updated December 6, 2026:** every workload on this page was re-measured on a Release player instead of a Development player. Earlier versions of this page showed numbers from a Windows x64 Mono Development Player.

## Frame time and creation cost

| Workload (ms) | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 64,000 float properties | 1.727 | 2.292 | 2.100 | 9.260 | 5.891 | 6.255 | 5.779 |
| 64,000 Vector3 properties | 1.916 | 2.319 | 1.992 | 10.030 | 5.814 | 7.923 | 7.963 |
| 50,000 Transform positions | 2.738 | 3.010 | 2.928 | 6.646 | 6.636 | 5.722 | 7.470 |
| 1,024 sequences with four children | 1.239 | 1.557 | 1.516 | 1.449 | 1.649 | - | - |
| Create 64,000 float tweens | 4.946 | 11.565 | 12.595 | 23.820 | 27.004 | 14.499 | 28.558 |
| Create 50,000 position tweens | 3.724 | 10.038 | 12.738 | 12.985 | 13.682 | 8.208 | 26.336 |

LeanTween and Unity Tweens cannot insert children at absolute times, so their sequence cells show a dash. Update rows cover 600 whole frames per launch after three warm-up frames, including rendering. Creation rows time one batch per launch after capacity and targets are prepared. MeatMotion used its dedicated LocalPositionTweens.AddWorldPosition batch for Transforms and its public MMotion factory for floats.

## Float frame times by launch

| Library | Run 1 | Run 2 | Run 3 | Median | P95 |
| --- | ---: | ---: | ---: | ---: | ---: |
| MeatMotion | 1.670 | 1.958 | 1.727 | 1.727 | 3.146 |
| LitMotion | 2.292 | 2.254 | 2.326 | 2.292 | 3.398 |
| MyMotion | 2.150 | 2.089 | 2.100 | 2.100 | 3.141 |
| PrimeTween | 9.260 | 9.728 | 9.190 | 9.260 | 10.548 |
| DOTween | 5.891 | 5.802 | 6.552 | 5.891 | 6.979 |
| LeanTween | 6.846 | 6.171 | 6.255 | 6.255 | 7.327 |
| Unity Tweens | 5.737 | 5.779 | 6.016 | 5.779 | 6.965 |

All values are in milliseconds. Median and P95 are the medians of the three per-launch statistics.

## Additional workloads

Labels identify the test and its parameters. Glyph and Vector3 rows measure whole frames. Other rows time a manual update or the named batch. For eight-update samples, the table gives milliseconds per update. Each cell is the median of three launch medians. A dash means the library has no equivalent feature or the combination was not measured.

| Workload (ms) | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `Churn.ReplaceOnePercent(1)` | 0.249 | 0.662 | 0.730 | - | 894.436 | - | - |
| `Churn.ReplaceOnePercent(997)` | 0.453 | 0.812 | 0.769 | - | 637.444 | - | - |
| `Collection.BoundWeighted64000` | 0.152 | 1.606 | 0.957 | - | 16.131 | - | - |
| `Collection.SampleCurves64000(False)` | 0.197 | 1.727 | 0.394 | - | - | - | - |
| `Collection.SampleCurves64000(True)` | 1.104 | 3.845 | 1.278 | - | - | - | - |
| `ComponentBinding.SpriteAlpha1024` | 0.014 | 0.058 | 0.023 | - | 0.063 | - | - |
| `Debugger.TrackedLifecycle1024(False)` | 0.180 | 1.119 | 0.653 | - | - | - | - |
| `Debugger.TrackedLifecycle1024(True)` | 0.377 | 1.138 | 0.655 | - | - | - | - |
| `Glyph.ChangingText` | 2.085 | 2.328 | 2.098 | - | - | - | - |
| `Glyph.Update` | 1.357 | 2.173 | - | - | - | - | - |
| `Handle.ValueTaskLifecycle1024` | 0.228 | 0.438 | 0.417 | - | - | - | - |
| `Integration.UniTaskLifecycle1024` | 0.234 | 0.429 | 0.371 | - | - | - | - |
| `LoopParityTests.DelayedYoyo64000` | 0.277 | 0.568 | - | - | 15.650 | - | - |
| `RenderPackage.VolumeWeights1024` | 0.0018 | 0.026 | 0.011 | - | 0.057 | - | - |
| `Scheduler.ManualFloat64000` | 0.249 | 0.574 | - | - | - | - | - |
| `String.ChangingText512(False,False)` | 0.019 | 0.089 | 0.093 | - | - | - | - |
| `String.ChangingText512(False,True)` | 0.019 | 0.080 | 0.094 | - | - | - | - |
| `String.ChangingText512(True,False)` | 0.025 | 0.155 | 0.183 | - | - | - | - |
| `String.ChangingText512(True,True)` | 0.024 | 0.137 | 0.170 | - | - | - | - |
| `String.Update1024(0)` | 0.020 | 0.070 | 0.130 | - | - | - | - |
| `String.Update1024(1)` | 0.050 | 0.071 | 0.131 | - | - | - | - |
| `String.Update1024(2)` | 0.021 | 0.109 | 0.160 | - | - | - | - |
| `UIText.SetTMPText256` | 0.043 | 0.096 | 0.095 | - | - | - | - |
| `VectorProperty.Varied` | 1.814 | 2.349 | 2.034 | 10.037 | 6.038 | 8.866 | 8.775 |
| `Vibration.Update4096(0)` | 0.030 | 0.091 | - | - | - | - | - |
| `Vibration.Update4096(1)` | 0.068 | 0.087 | - | - | - | - | - |
| `Vibration.Update4096(2)` | 0.063 | 0.101 | - | - | - | - | - |

Churn takes a replacement stride. The curve flag enables weights, the debugger flag reads tracking details, and the two ChangingText512 flags enable rich text and Japanese text. String modes 0, 1 and 2 select plain, scrambled and rich text. Vibration modes 0, 1 and 2 select punch, random shake and Perlin shake.

DOTween ran on the same manual clock, through `UpdateType.Manual` and `DOTween.ManualUpdate`, with the same counts, steps and value checks. DOTween has no per-loop delay, so its `DelayedYoyo64000` is an endlessly looping sequence that starts with an interval. DOTween's `Churn` frames include 640 `Kill` calls and creations and took 0.6 to 0.9 seconds each.

The fixed-text MyMotion glyph case exceeded the uploaded vertex error tolerance. Its changing-text result passed the geometry check and is included.
