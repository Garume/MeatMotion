# Standalone Bulk comparison at f6779cd

The first completed run used ordinary `Bind` on both sides. At 1,000 tweens, all ten conditions had a lower median steady update time for Bulk. Across all three sizes, the count was 28 out of 30 conditions and 216 out of 240 individual pairs.

| Steady update time for 1,000 tweens | IL2CPP LitMotion (µs) | IL2CPP Bulk (µs) | Paired ratio | CoreCLR LitMotion (µs) | CoreCLR Bulk (µs) | Paired ratio |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Six types | 65.275 | 15.500 | 0.246 | 67.100 | 17.050 | 0.254 |
| Three types | 56.125 | 14.000 | 0.252 | 64.650 | 16.100 | 0.240 |
| Float | 18.350 | 13.850 | 0.805 | 31.850 | 15.100 | 0.473 |
| Six types with replacement | 59.375 | 18.525 | 0.320 | 72.750 | 20.600 | 0.288 |
| Float with two setters | 17.700 | 15.500 | 0.880 | 33.150 | 29.150 | 0.910 |

There were losses. Two float setters on IL2CPP took 1.065× as long at 4,096 and 1.107× at 50,000. On CoreCLR, creating six types at 1,000 and running their first update after launch took 33.50 ms for Bulk and 28.78 ms for LitMotion (paired ratio 1.175). At 4,096 with replacement, repeated creation plus the first update took 1.741× as long.

## Data

| Run | Conditions | Individual pairs and output hashes |
| --- | --- | --- |
| Bind, continuous updates | [30 conditions](bu1fixed.csv) | [240 pairs](bu1fixed-pairs.csv) |

Each pair used the same input in two separate launches of the same player. The order alternates by input, with four starts per side in every condition. The paired ratio is the median of the eight Bulk / LitMotion ratios. Time columns show separate medians, so dividing them may give a different ratio. Values below 1 favor Bulk. The `_faster` column counts strictly shorter Bulk times.

- `run` uses float, Vector2, Vector3, Vector4, Color and Quaternion. `t3` uses float, Vector3 and Color. `t1` uses float. `churn` replaces completed tweens. `two` uses two setters for float. Counts are totals across types.
- `cold` covers the first creation and update after launch. The harness creates a fresh batch for timing. `steady` and `p95` use 240 updates after exactly 330 updates. Any remaining wait at update 300 passes without extra updates.
- `create_once` covers one creation and first update after steady timing. `repeat` is the median of 15 further creation and first update totals. `create` and `first` give the separate medians. All `_us` values are microseconds.
- The JIT columns measure process-wide changes in compilation count and time on CoreCLR. IL2CPP leaves those columns empty. No inputs were removed for timing, GC or compilation activity.
- All 720 paired output snapshots from 480 launches matched byte for byte, with zero timeouts. The hashes cover all targets at updates 30, 300 and 570. This directory includes measurements and hashes. The original target dumps and local logs stay outside the repository.

## Scope

[MeatMotion.Bulk](../../../../src/MeatMotion/Assets/MeatMotion/BULK.md) is a fork of [LitMotion 61a1992](https://github.com/annulusgames/LitMotion/tree/61a199226bffc2aa9645c9d6b266028381b0ac95). The run used the standalone package without the older MMotion initialization thread. There was no explicit capacity reservation. Both implementations shipped in one release player per backend.

The test machine ran Windows x64, Unity 6000.7.0b11 and Burst 2.0.0 with 23 job workers. Rendering was disabled. The scheduling policy was developed on this machine. The difference includes job startup and synchronization, which are especially visible when distributing 1,000 tweens across six types. These times do not predict full game frame rates.

## Reproduce the continuous Bind run

Use the [standalone player instructions](../../RUN-BULK.md) from the measured commit `f6779cd5dd621515367d776b530b4dca3c04b7d5`. The package was `com.garume.meat-motion-bulk` version `0.2.0-adaptive.b1641afb5eb13` with SHA-256 `f63807d5990fc70a55596ef4f332d57015ec0ba722d3d51623b992487aba8619`.

The eight inputs were fixed before timing. For each integer from 1 through 8, compute SHA-256 of ASCII `MeatMotion.Bulk standalone v1\n<lowercase package SHA-256>\n<integer>\n` with LF line endings. Read the first eight bytes as an unsigned big-endian integer, take the remainder modulo 2,147,483,646 and add 1. None of these eight inputs overlapped the development runs used for selection.

From `benchmarks/Audit`, set `$project` to the staged `benchmarks/Audit` directory. The example assumes a build suffix of `-solo` and a new output directory.

```powershell
$seeds = '721924532,122668174,311650750,927122290,772460905,2044622718,735677706,872218813'
py -B run_bulk.py runs/fixed --project $project --tag solo --mode mix --rows run,t3,t1,churn,two --counts 1000,4096,50000 --seeds $seeds --backends IL2CPP,CoreCLR --settle fixed
if ($LASTEXITCODE -ne 0) { throw 'Run failed' }
py -B run_bulk.py runs/fixed --verify
```

To recompute the paired medians and check the published tables without Unity, run `py -B results/u1/verify.py`. This checks the tables against each other. Reproducing the timings and validating newly produced binary outputs requires the player.
