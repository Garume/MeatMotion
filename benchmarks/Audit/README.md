# MeatMotion and LitMotion audit

For the separate `MeatMotion.Bulk` comparison against LitMotion `61a1992`, see the [reproduction guide](RUN-BULK.md).
The historical measurements below use the original `MeatMotion.MMotion` engine.

This project times MeatMotion against LitMotion with the same public API on both sides: `Create`, `WithEase`, `WithDelay`, `WithLoops`, `WithOnComplete`, `WithOnLoopComplete`, `Bind(target, Action<T, TTarget>)` with the same static setters, `Bind(Action<T>)` closures, `BindToPosition`, sequences, `Time`, `PlaybackSpeed`, `TryCancel` and `await`. Neither library reserves capacity. Both run in the same Release player. The library adapters are [`MeatLib.cs`](Assets/Audit/MeatLib.cs) and [`LitLib.cs`](Assets/Audit/LitLib.cs); the workloads and the timing are in [`AuditProbe.cs`](Assets/Audit/AuditProbe.cs).

The results below are from **one machine**: AMD Ryzen AI 9 HX 370 (12 cores, 24 threads), Windows 11, 64 GB, a desktop that was also running other applications. Unity 6000.7.0b11, Windows x64 Release players for Mono, IL2CPP and CoreCLR. LitMotion `a0bc456` (2.0.2), MeatMotion at commit `20f5c81`. The exact sources are hashed in [`results/meta.txt`](results/meta.txt). Other machines, especially ones with fewer cores, can rank the libraries differently: LitMotion spreads its update over every job worker (23 here), MeatMotion uses at most 8.

## Method

- **Same frames for both.** Each workload is created, runs 30 frames (values dumped and compared), then is driven for 0.5 s of wall time so CoreCLR can tier its code up. It is then torn down and created again, and both libraries run the same 30 untimed frames and then 240 timed samples from the same state. A sample is one frame; in manual mode with small counts it is a fixed block of frames that depends only on the count (N ≥ 4,096: 1; ≥ 256: 8; otherwise 64), so both libraries still run the same frames.
- **Garbage collection stays automatic** on every runtime.
- **p95** is the nearest-rank 95th percentile of the samples; **worst** is the largest sample.
- **Creation** is the time to create and bind the workload's tweens in a world that was just reset (`create_us`). **First update** is the update right after it (`first_update_us`): MeatMotion builds its pages there, so the two are also given together (`create_first_us`).
- **Rounds.** 6 rounds of the manual and player-loop modes on every runtime, 4 rounds of the two-worker mode on IL2CPP and CoreCLR: 304 launches. In a round both libraries run in separate launches with the same shuffled workload order (`AUDIT_SEED` = round); each library goes first in half of the rounds, and the backend order rotates from round to round. A row's value is the median over rounds of each launch's value; "wins" counts the rounds in which MeatMotion was faster. Every launch is listed before the first one starts ([`run.sh`](run.sh)), and [`summarize.py`](summarize.py) fails on any launch, row or value dump that is missing.
- **Modes.**
  - *loop*: both use their default `MotionScheduler.Update` and Unity's own frames (`Time.captureDeltaTime` = 1/60); neither calls `WithScheduler`. A sample is the library's player-loop system, timed by systems placed right before and after it, plus the workload's own calls in that frame. This is how a game uses either library.
  - *manual*: both libraries are driven by a `ManualMotionDispatcher`. LitMotion's looks its runner up in a dictionary on every creation (about 30 ns on IL2CPP and CoreCLR); that cost is inside every frame that creates tweens.
  - *w2*: as manual, with `JobsUtility.JobWorkerCount = 2` for both (IL2CPP and CoreCLR).
- **Sets.**
  - *main*: the workloads MeatMotion was tuned on (uniform floats, UI-like yoyo tweens with delays, tweens that end and are recreated, cancels, seeks and speed changes, sequences, Transform positions, Vector3 and Color values).
  - *validation*: completion callbacks (`WithOnComplete`), `await` continuations (also inside an `async` method), closure `Bind(Action<float>)` and loop callbacks. This set was added after the tuning. Its losses were then worked on (loop callbacks, ends with callbacks or awaits), so it is no longer held out.
  - *odd*: counts that do not match MeatMotion's page size (256): 15, 100, 1,000 and 5,000.
  - *small*: 2 to 48 tweens. It was added to choose how few tweens MeatMotion still advances as a page (`MotionPage.Runs`), using it and the 15-tween rows of *odd*; those rows are tuning data, not an independent check.
- **Values.** After the 30 check frames and after the timed frames, every target value of both libraries, and the counts of completion, continuation and loop callbacks, are written to a file and compared one by one ([`compare.py`](compare.py)). In this run 9,784 pairs of files were compared; the largest difference was 6.6e-4, except 23 files of looping sequences whose last timed frame falls exactly on a loop boundary: there one library writes the end of the loop (1) and the other the start of the next (0), depending on the rounding of the accumulated clock. The values after 30 frames agree in those runs as well.

## Results

The tables show MeatMotion / LitMotion, the ratio of the medians (below 1: MeatMotion faster) and the rounds MeatMotion won. They are generated by [`tables.py`](tables.py) from [`results/summary-v98.csv`](results/summary-v98.csv), which also holds every round's value, the mean, CPU time, GC counts and memory; [`results/tables-v98.md`](results/tables-v98.md) has every table it prints. `idle` is not counted.

### Rows where MeatMotion is slower: frame median

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 0 of 49 (0 of 41) | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.07) | 1 of 49 (1 of 41): `v3-ui` 64,000 (1.03) |
| loop, validation | 0 of 19 (0 of 18) | 0 of 19 (0 of 18) | 0 of 19 (0 of 18) |
| loop, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| loop, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| manual, main | 0 of 49 (0 of 41) | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.00) | 2 of 49 (2 of 41): `v3-ui` 64,000 (1.03), `v3-natural` 64,000 (1.02) |
| manual, validation | 0 of 19 (0 of 18) | 0 of 19 (0 of 18) | 0 of 19 (0 of 18) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 1 of 17 (1 of 16): `v3-ui` 1,000 (1.11) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| w2, main | — | 1 of 49 (1 of 41): `transform-mixed` 256 (1.10) | 2 of 49 (2 of 41): `v3-ui` 256 (1.11), `transform-mixed` 256 (1.11) |

### Rows where MeatMotion is slower: p95 sample

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.32) | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.23) | 3 of 49 (2 of 41): `v3-natural` 64,000 (1.29), `churn` 256 (1.07), `v3-ui` 64,000 (1.06) |
| loop, validation | 1 of 19 (1 of 18): `natural-oncomplete` 64,000 (1.02) | 2 of 19 (2 of 18): `natural-oncomplete` 64,000 (1.09), `natural-await` 64,000 (1.07) | 2 of 19 (2 of 18): `natural-oncomplete` 64,000 (1.22), `natural-asyncawait` 64,000 (1.12) |
| loop, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| loop, small | 1 of 40 (1 of 32): `delay-loop-cancel` 15 (1.28) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32), 1 tie |
| manual, main | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.13), `seek` 32,000 (1.02) | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.13) | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.49), `v3-ui` 64,000 (1.06) |
| manual, validation | 1 of 19 (1 of 18): `natural-await` 64,000 (1.07) | 1 of 19 (1 of 18): `natural-await` 64,000 (1.09) | 1 of 19 (1 of 18): `natural-asyncawait` 64,000 (1.04) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 2 of 40 (2 of 32): `v3-natural` 2 (1.18), `natural-end` 2 (1.10) |
| w2, main | — | 3 of 49 (3 of 41): `seek` 32,000 (1.17), `transform-mixed` 256 (1.04), `v3-ui` 256 (1.02) | 0 of 49 (0 of 41) |

### Rows where MeatMotion is slower: worst sample

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 5 of 49 (5 of 41): `v3-natural` 64,000 (1.65), `seek` 128 (1.32), `natural-end` 64,000 (1.25), `natural-end` 16 (1.10), `v3-ui` 16 (1.07) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.54), `natural-end` 64,000 (1.43), `v3-ui` 64,000 (1.07) | 8 of 49 (7 of 41): `v3-natural` 64,000 (1.58), `natural-end` 16 (1.52), `natural-end` 64,000 (1.28), `churn` 256 (1.13), `transform-shared` 16 (1.09), `interactive` 64,000 (1.04) … |
| loop, validation | 2 of 19 (2 of 18): `natural-await` 64,000 (1.21), `natural-oncomplete` 64,000 (1.14) | 4 of 19 (4 of 18): `natural-oncomplete` 64,000 (1.49), `natural-await` 64,000 (1.32), `natural-asyncawait` 64,000 (1.16), `natural-asyncawait` 4,096 (1.08) | 2 of 19 (2 of 18): `natural-oncomplete` 64,000 (1.29), `natural-await` 64,000 (1.21) |
| loop, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 1 of 17 (1 of 16): `v3-natural` 5,000 (1.01) |
| loop, small | 10 of 40 (10 of 32), 1 tie: `delay-loop-cancel` 8 (1.75), `natural-end` 2 (1.73), `v3-natural` 12 (1.62), `delay-loop-cancel` 15 (1.37), `v3-ui` 15 (1.32), `v3-natural` 4 (1.28) … | 2 of 40 (2 of 32), 1 tie: `v3-natural` 2 (1.62), `v3-ui` 2 (1.33) | 7 of 40 (7 of 32): `ui-mixed` 24 (2.12), `delay-loop-cancel` 15 (2.00), `natural-end` 2 (1.74), `v3-natural` 2 (1.43), `delay-loop-cancel` 8 (1.10), `natural-end` 12 (1.07) … |
| manual, main | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.12), `natural-end` 64,000 (1.05), `seek` 32,000 (1.01) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.52), `natural-end` 64,000 (1.28), `seek` 32,000 (1.09) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.44), `natural-end` 64,000 (1.28), `v3-ui` 64,000 (1.15) |
| manual, validation | 5 of 19 (5 of 18): `natural-asyncawait` 4,096 (2.31), `natural-oncomplete` 64,000 (1.22), `natural-closure` 256 (1.22), `natural-await` 64,000 (1.13), `natural-asyncawait` 64,000 (1.01) | 6 of 19 (6 of 18): `natural-asyncawait` 256 (1.81), `natural-await` 64,000 (1.58), `natural-oncomplete` 64,000 (1.24), `natural-asyncawait` 64,000 (1.15), `natural-asyncawait` 4,096 (1.12), `ui-loopcallback` 64,000 (1.11) | 2 of 19 (2 of 18): `natural-await` 64,000 (1.27), `natural-oncomplete` 64,000 (1.26) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 1 of 17 (1 of 16): `v3-ui` 15 (1.38) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| w2, main | — | 4 of 49 (4 of 41): `color-mixed` 256 (1.33), `seek` 32,000 (1.32), `v3-natural` 64,000 (1.25), `natural-end` 64,000 (1.06) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.15), `v3-natural` 4,096 (1.05), `seek` 32,000 (1.04) |

### Rows where MeatMotion is slower: creation plus first update

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 7 of 49 (7 of 41): `natural-end` 256 (2.14), `color-mixed` 64,000 (1.58), `v3-natural` 64,000 (1.22), `transform-mixed` 4,096 (1.21), `v3-ui` 64,000 (1.16), `transform-mixed` 16,384 (1.15) … | 3 of 49 (3 of 41): `color-mixed` 64,000 (1.13), `v3-natural` 64,000 (1.11), `natural-end` 256 (1.00) | 4 of 49 (4 of 41): `natural-end` 256 (2.47), `color-mixed` 64,000 (1.11), `color-mixed` 4,096 (1.06), `v3-natural` 64,000 (1.05) |
| loop, validation | 4 of 19 (4 of 18): `ui-loopcallback` 256 (5.64), `ui-closure` 256 (2.65), `natural-oncomplete` 256 (2.06), `natural-closure` 256 (1.40) | 1 of 19 (1 of 18): `ui-loopcallback` 256 (2.14) | 4 of 19 (4 of 18): `ui-loopcallback` 256 (6.19), `ui-closure` 256 (2.36), `natural-oncomplete` 256 (2.01), `natural-closure` 256 (1.48) |
| loop, odd | 4 of 17 (4 of 16): `ui-mixed` 1,000 (2.63), `v3-ui` 5,000 (2.41), `natural-end` 5,000 (1.46), `v3-natural` 5,000 (1.03) | 2 of 17 (2 of 16): `v3-ui` 5,000 (1.18), `ui-mixed` 1,000 (1.01) | 5 of 17 (5 of 16): `v3-ui` 5,000 (3.64), `natural-end` 5,000 (3.26), `ui-mixed` 1,000 (2.79), `ui-mixed` 100 (1.06), `ui-mixed` 5,000 (1.04) |
| loop, small | 12 of 40 (12 of 32): `v3-ui` 2 (9.53), `natural-end` 8 (2.97), `ui-mixed` 2 (1.93), `v3-ui` 15 (1.74), `v3-ui` 8 (1.16), `ui-mixed` 8 (1.11) … | 5 of 40 (5 of 32): `natural-end` 8 (2.45), `v3-ui` 2 (1.33), `v3-ui` 15 (1.15), `v3-ui` 12 (1.10), `v3-natural` 8 (1.07) | 13 of 40 (13 of 32): `v3-ui` 2 (17.94), `natural-end` 8 (3.64), `ui-mixed` 2 (3.00), `v3-ui` 15 (1.50), `v3-ui` 12 (1.32), `delay-loop-cancel` 15 (1.26) … |
| manual, main | 16 of 49 (16 of 41): `natural-end` 256 (2.28), `transform-mixed` 16,384 (1.54), `v3-ui` 64,000 (1.47), `v3-ui` 4,096 (1.40), `color-mixed` 64,000 (1.35), `transform-mixed` 4,096 (1.34) … | 0 of 49 (0 of 41) | 11 of 49 (11 of 41): `natural-end` 256 (3.09), `v3-ui` 64,000 (1.23), `transform-shared` 16,384 (1.10), `delay-loop-cancel` 64,000 (1.09), `color-mixed` 64,000 (1.08), `transform-roots` 16,384 (1.07) … |
| manual, validation | 9 of 19 (9 of 18): `ui-loopcallback` 256 (5.16), `ui-closure` 256 (2.81), `natural-oncomplete` 256 (2.15), `natural-closure` 256 (1.36), `ui-loopcallback` 64,000 (1.25), `ui-loopcallback` 4,096 (1.14) … | 2 of 19 (2 of 18): `ui-loopcallback` 256 (1.93), `ui-closure` 256 (1.03) | 6 of 19 (6 of 18): `ui-loopcallback` 256 (5.37), `ui-closure` 256 (2.77), `natural-oncomplete` 256 (2.18), `natural-closure` 256 (1.31), `ui-closure` 4,096 (1.20), `ui-loopcallback` 64,000 (1.16) |
| manual, odd | 4 of 17 (4 of 16): `ui-mixed` 1,000 (2.93), `v3-ui` 5,000 (2.42), `natural-end` 5,000 (1.76), `v3-natural` 5,000 (1.10) | 1 of 17 (1 of 16): `v3-ui` 5,000 (1.02) | 4 of 17 (4 of 16): `ui-mixed` 1,000 (3.40), `v3-ui` 5,000 (3.26), `natural-end` 5,000 (3.22), `ui-mixed` 5,000 (1.18) |
| manual, small | 4 of 40 (4 of 32): `v3-ui` 2 (7.89), `natural-end` 8 (2.86), `v3-ui` 15 (1.86), `ui-mixed` 2 (1.70) | 2 of 40 (2 of 32): `natural-end` 8 (2.03), `v3-ui` 2 (1.10) | 6 of 40 (6 of 32): `v3-ui` 2 (12.50), `natural-end` 8 (3.58), `ui-mixed` 2 (2.69), `v3-ui` 15 (1.96), `delay-loop-cancel` 15 (1.13), `v3-natural` 8 (1.07) |
| w2, main | — | 0 of 49 (0 of 41) | 9 of 49 (9 of 41): `v3-ui` 4,096 (1.28), `transform-shared` 4,096 (1.25), `transform-shared` 16,384 (1.23), `v3-natural` 4,096 (1.11), `transform-roots` 4,096 (1.10), `v3-ui` 64,000 (1.09) … |

### Rows where MeatMotion is slower: first update after creation

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 22 of 49 (19 of 41): `natural-end` 256 (14.06), `interactive` 64,000 (3.99), `ui-mixed` 64,000 (3.69), `delay-loop-cancel` 64,000 (3.45), `natural-end` 64,000 (2.52), `churn` 64,000 (2.21) … | 19 of 49 (16 of 41): `ui-mixed` 64,000 (4.97), `interactive` 64,000 (4.61), `delay-loop-cancel` 64,000 (4.40), `natural-end` 64,000 (3.15), `natural-end` 256 (2.89), `churn` 64,000 (2.16) … | 18 of 49 (15 of 41): `natural-end` 256 (15.86), `delay-loop-cancel` 64,000 (3.72), `ui-mixed` 64,000 (3.41), `interactive` 64,000 (3.19), `natural-end` 64,000 (2.81), `churn` 64,000 (1.75) … |
| loop, validation | 18 of 19 (17 of 18): `ui-closure` 256 (7.56), `natural-await` 64,000 (4.59), `ui-loopcallback` 64,000 (4.19), `ui-closure` 64,000 (3.13), `natural-oncomplete` 64,000 (2.90), `natural-asyncawait` 64,000 (2.87) … | 15 of 19 (14 of 18): `ui-loopcallback` 64,000 (5.20), `natural-await` 64,000 (5.06), `ui-closure` 64,000 (3.34), `natural-asyncawait` 64,000 (3.21), `natural-oncomplete` 64,000 (2.97), `ui-closure` 256 (2.48) … | 14 of 19 (13 of 18): `ui-closure` 256 (7.82), `ui-closure` 64,000 (3.14), `ui-loopcallback` 64,000 (3.13), `natural-await` 64,000 (2.53), `natural-asyncawait` 64,000 (2.44), `natural-closure` 64,000 (2.18) … |
| loop, odd | 9 of 17 (8 of 16): `ui-mixed` 1,000 (11.38), `natural-end` 5,000 (9.97), `v3-ui` 5,000 (8.11), `ui-mixed` 5,000 (2.36), `ui-mixed` 15 (1.33), `first-uniform` 64,000 (1.29) … | 9 of 17 (8 of 16): `ui-mixed` 1,000 (3.85), `natural-end` 5,000 (2.93), `ui-mixed` 5,000 (2.16), `first-uniform` 64,000 (1.31), `ui-mixed` 100 (1.17), `natural-end` 1,000 (1.15) … | 9 of 17 (8 of 16): `natural-end` 5,000 (12.64), `v3-ui` 5,000 (12.59), `ui-mixed` 1,000 (10.87), `ui-mixed` 5,000 (1.94), `ui-mixed` 100 (1.63), `ui-mixed` 15 (1.34) … |
| loop, small | 19 of 40 (18 of 32): `natural-end` 8 (29.24), `v3-ui` 2 (15.89), `ui-mixed` 24 (1.66), `ui-mixed` 48 (1.61), `ui-mixed` 8 (1.59), `ui-mixed` 15 (1.53) … | 12 of 40 (11 of 32): `natural-end` 8 (5.88), `v3-ui` 2 (1.59), `delay-loop-cancel` 48 (1.46), `v3-ui` 12 (1.37), `first-uniform` 64,000 (1.34), `ui-mixed` 12 (1.33) … | 21 of 40 (20 of 32): `natural-end` 8 (38.52), `v3-ui` 2 (29.91), `ui-mixed` 48 (1.69), `delay-loop-cancel` 48 (1.58), `delay-loop-cancel` 15 (1.45), `natural-end` 4 (1.43) … |
| manual, main | 19 of 49 (16 of 41): `natural-end` 256 (10.84), `interactive` 64,000 (5.48), `ui-mixed` 64,000 (5.27), `delay-loop-cancel` 64,000 (3.87), `natural-end` 64,000 (2.78), `churn` 64,000 (2.10) … | 17 of 49 (14 of 41): `ui-mixed` 64,000 (6.24), `interactive` 64,000 (4.76), `delay-loop-cancel` 64,000 (4.04), `natural-end` 64,000 (2.85), `natural-end` 256 (2.41), `uniform` 64,000 (2.07) … | 18 of 49 (15 of 41): `natural-end` 256 (17.12), `interactive` 64,000 (4.13), `ui-mixed` 64,000 (3.79), `delay-loop-cancel` 64,000 (3.47), `natural-end` 64,000 (2.77), `churn` 64,000 (1.73) … |
| manual, validation | 16 of 19 (15 of 18): `ui-closure` 64,000 (8.43), `ui-closure` 256 (6.89), `ui-loopcallback` 64,000 (5.84), `natural-await` 64,000 (4.30), `natural-oncomplete` 64,000 (2.89), `natural-asyncawait` 64,000 (2.84) … | 15 of 19 (14 of 18): `ui-closure` 64,000 (6.68), `ui-loopcallback` 64,000 (5.82), `natural-await` 64,000 (5.29), `natural-asyncawait` 64,000 (3.45), `ui-closure` 256 (2.72), `natural-oncomplete` 64,000 (2.64) … | 12 of 19 (11 of 18): `ui-closure` 256 (22.02), `ui-closure` 64,000 (5.06), `ui-loopcallback` 64,000 (4.06), `natural-await` 64,000 (3.06), `natural-asyncawait` 64,000 (2.46), `natural-oncomplete` 64,000 (2.11) … |
| manual, odd | 7 of 17 (6 of 16): `ui-mixed` 1,000 (12.15), `natural-end` 5,000 (11.74), `v3-ui` 5,000 (7.33), `ui-mixed` 5,000 (2.02), `ui-mixed` 100 (1.28), `natural-end` 1,000 (1.23) … | 5 of 17 (4 of 16): `ui-mixed` 1,000 (3.80), `natural-end` 5,000 (2.97), `ui-mixed` 5,000 (2.36), `v3-ui` 5,000 (1.35), `first-uniform` 64,000 (1.06) | 8 of 17 (7 of 16): `ui-mixed` 1,000 (27.94), `natural-end` 5,000 (12.78), `v3-ui` 5,000 (10.91), `ui-mixed` 5,000 (2.25), `first-uniform` 64,000 (1.27), `ui-mixed` 100 (1.22) … |
| manual, small | 7 of 40 (6 of 32), 1 tie: `natural-end` 8 (22.02), `v3-ui` 2 (12.82), `first-uniform` 64,000 (1.44), `ui-mixed` 15 (1.13), `delay-loop-cancel` 48 (1.12), `ui-mixed` 48 (1.08) … | 4 of 40 (3 of 32): `natural-end` 8 (4.32), `v3-ui` 2 (1.33), `first-uniform` 64,000 (1.05), `ui-mixed` 12 (1.02) | 5 of 40 (4 of 32), 1 tie: `natural-end` 8 (32.79), `v3-ui` 2 (18.57), `first-uniform` 64,000 (1.29), `natural-end` 48 (1.05), `delay-loop-cancel` 48 (1.04) |
| w2, main | — | 17 of 49 (12 of 41): `ui-mixed` 64,000 (5.14), `delay-loop-cancel` 64,000 (3.65), `interactive` 64,000 (3.06), `ui-mixed` 4,096 (2.42), `natural-end` 64,000 (2.27), `churn` 64,000 (2.25) … | 15 of 49 (12 of 41): `ui-mixed` 64,000 (3.10), `interactive` 64,000 (2.11), `delay-loop-cancel` 64,000 (2.01), `uniform` 64,000 (1.92), `natural-end` 64,000 (1.88), `ui-mixed` 4,096 (1.83) … |

### Player loop, main set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 294 / 766 (0.38, 6/6) | 198 / 556 (0.36, 6/6) | 163 / 418 (0.39, 6/6) |
| `color-mixed` 64,000 | 772 / 970 (0.80, 6/6) | 402 / 656 (0.61, 6/6) | 333 / 474 (0.70, 6/6) |
| `delay-loop-cancel` 64,000 | 469 / 690 (0.68, 6/6) | 317 / 532 (0.60, 6/6) | 276 / 450 (0.61, 6/6) |
| `first-uniform` 64,000 | 98 / 511 (0.19, 6/6) | 86 / 349 (0.24, 6/6) | 109 / 382 (0.28, 6/6) |
| `interactive` 64,000 | 519 / 704 (0.74, 6/6) | 393 / 542 (0.73, 6/6) | 411 / 426 (0.96, 4/6) |
| `natural-end` 64,000 | 880 / 1,177 (0.75, 6/6) | 735 / 877 (0.84, 6/6) | 482 / 657 (0.73, 6/6) |
| `seek` 32,000 | 5,711 / 8,877 (0.64, 6/6) | 2,317 / 4,363 (0.53, 6/6) | 1,226 / 3,004 (0.41, 6/6) |
| `sequence` 32,000 | 2,228 / 4,669 (0.48, 6/6) | 797 / 2,516 (0.32, 6/6) | 528 / 1,770 (0.30, 6/6) |
| `transform-mixed` 16,384 | 413 / 438 (0.94, 6/6) | 304 / 354 (0.86, 5/6) | 308 / 377 (0.82, 6/6) |
| `transform-roots` 16,384 | 333 / 423 (0.79, 6/6) | 228 / 382 (0.60, 6/6) | 256 / 365 (0.70, 6/6) |
| `transform-shared` 16,384 | 408 / 471 (0.87, 6/6) | 249 / 322 (0.77, 6/6) | 313 / 384 (0.81, 6/6) |
| `ui-mixed` 64,000 | 419 / 581 (0.72, 6/6) | 331 / 436 (0.76, 6/6) | 344 / 395 (0.87, 6/6) |
| `uniform` 64,000 | 98 / 513 (0.19, 6/6) | 78 / 356 (0.22, 6/6) | 108 / 312 (0.35, 6/6) |
| `v3-natural` 64,000 | 1,721 / 1,799 (0.96, 3/6) | 1,298 / 1,212 (1.07, 2/6) | 843 / 898 (0.94, 5/6) |
| `v3-ui` 64,000 | 767 / 836 (0.92, 6/6) | 452 / 560 (0.81, 6/6) | 437 / 423 (1.03, 1/6) |

### Player loop, validation set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 102 / 507 (0.20, 6/6) | 97 / 345 (0.28, 6/6) | 109 / 390 (0.28, 6/6) |
| `natural-asyncawait` 64,000 | 1,826 / 2,103 (0.87, 6/6) | 1,498 / 1,575 (0.95, 6/6) | 832 / 983 (0.85, 6/6) |
| `natural-await` 64,000 | 1,053 / 1,210 (0.87, 6/6) | 858 / 871 (0.99, 4/6) | 568 / 683 (0.83, 6/6) |
| `natural-closure` 64,000 | 2,547 / 5,731 (0.44, 6/6) | 2,088 / 3,760 (0.56, 6/6) | 957 / 2,366 (0.40, 6/6) |
| `natural-oncomplete` 64,000 | 1,061 / 1,125 (0.94, 5/6) | 832 / 846 (0.98, 4/6) | 620 / 660 (0.94, 6/6) |
| `ui-closure` 64,000 | 1,024 / 1,297 (0.79, 6/6) | 879 / 1,001 (0.88, 6/6) | 414 / 490 (0.85, 6/6) |
| `ui-loopcallback` 64,000 | 432 / 575 (0.75, 6/6) | 348 / 418 (0.83, 6/6) | 370 / 399 (0.93, 6/6) |

### Manual dispatcher, main set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 317 / 678 (0.47, 6/6) | 211 / 527 (0.40, 6/6) | 161 / 368 (0.44, 6/6) |
| `color-mixed` 64,000 | 753 / 889 (0.85, 5/6) | 404 / 618 (0.65, 6/6) | 349 / 455 (0.77, 6/6) |
| `delay-loop-cancel` 64,000 | 481 / 660 (0.73, 6/6) | 303 / 507 (0.60, 6/6) | 304 / 400 (0.76, 6/6) |
| `first-uniform` 64,000 | 97 / 504 (0.19, 6/6) | 96 / 356 (0.27, 6/6) | 108 / 310 (0.35, 6/6) |
| `interactive` 64,000 | 526 / 649 (0.81, 6/6) | 395 / 477 (0.83, 6/6) | 397 / 426 (0.93, 5/6) |
| `natural-end` 64,000 | 927 / 1,346 (0.69, 6/6) | 718 / 943 (0.76, 6/6) | 499 / 656 (0.76, 6/6) |
| `seek` 32,000 | 3,318 / 3,772 (0.88, 6/6) | 1,157 / 1,529 (0.76, 5/6) | 670 / 1,025 (0.65, 5/6) |
| `sequence` 32,000 | 2,080 / 4,313 (0.48, 6/6) | 809 / 2,255 (0.36, 6/6) | 466 / 1,565 (0.30, 6/6) |
| `transform-mixed` 16,384 | 411 / 428 (0.96, 4/6) | 271 / 344 (0.79, 6/6) | 304 / 356 (0.85, 6/6) |
| `transform-roots` 16,384 | 326 / 415 (0.79, 6/6) | 220 / 356 (0.62, 6/6) | 244 / 341 (0.71, 6/6) |
| `transform-shared` 16,384 | 409 / 477 (0.86, 6/6) | 248 / 327 (0.76, 6/6) | 314 / 381 (0.83, 6/6) |
| `ui-mixed` 64,000 | 425 / 580 (0.73, 6/6) | 319 / 423 (0.75, 6/6) | 346 / 393 (0.88, 5/6) |
| `uniform` 64,000 | 98 / 521 (0.19, 6/6) | 97 / 355 (0.27, 6/6) | 108 / 323 (0.33, 6/6) |
| `v3-natural` 64,000 | 1,661 / 1,935 (0.86, 4/6) | 1,275 / 1,272 (1.00, 2/6) | 852 / 838 (1.02, 4/6) |
| `v3-ui` 64,000 | 736 / 824 (0.89, 6/6) | 434 / 522 (0.83, 6/6) | 436 / 422 (1.03, 2/6) |

### Manual dispatcher, validation set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 97 / 511 (0.19, 6/6) | 98 / 343 (0.28, 6/6) | 85 / 307 (0.28, 6/6) |
| `natural-asyncawait` 64,000 | 1,922 / 2,064 (0.93, 4/6) | 1,564 / 1,719 (0.91, 6/6) | 822 / 960 (0.86, 6/6) |
| `natural-await` 64,000 | 1,070 / 1,151 (0.93, 6/6) | 855 / 912 (0.94, 6/6) | 570 / 668 (0.85, 5/6) |
| `natural-closure` 64,000 | 2,561 / 5,722 (0.45, 6/6) | 2,132 / 3,797 (0.56, 6/6) | 838 / 2,164 (0.39, 6/6) |
| `natural-oncomplete` 64,000 | 1,096 / 1,182 (0.93, 4/6) | 853 / 905 (0.94, 6/6) | 592 / 652 (0.91, 4/6) |
| `ui-closure` 64,000 | 948 / 1,270 (0.75, 6/6) | 838 / 990 (0.85, 6/6) | 411 / 480 (0.86, 6/6) |
| `ui-loopcallback` 64,000 | 419 / 597 (0.70, 6/6) | 333 / 425 (0.78, 6/6) | 373 / 389 (0.96, 6/6) |

### Two job workers, manual dispatcher, main set, frame median (µs)

| Workload | IL2CPP | CoreCLR |
|---|---|---|
| `churn` 64,000 | 207 / 536 (0.39, 4/4) | 148 / 405 (0.37, 4/4) |
| `color-mixed` 64,000 | 511 / 906 (0.56, 4/4) | 399 / 738 (0.54, 4/4) |
| `delay-loop-cancel` 64,000 | 405 / 758 (0.53, 4/4) | 358 / 658 (0.54, 4/4) |
| `first-uniform` 64,000 | 96 / 355 (0.27, 4/4) | 84 / 340 (0.25, 4/4) |
| `interactive` 64,000 | 580 / 902 (0.64, 4/4) | 568 / 893 (0.64, 4/4) |
| `natural-end` 64,000 | 724 / 1,359 (0.53, 4/4) | 500 / 1,037 (0.48, 4/4) |
| `seek` 32,000 | 1,286 / 1,554 (0.83, 4/4) | 680 / 1,065 (0.64, 4/4) |
| `sequence` 32,000 | 981 / 1,362 (0.72, 3/4) | 425 / 1,055 (0.40, 4/4) |
| `transform-mixed` 16,384 | 298 / 419 (0.71, 4/4) | 296 / 450 (0.66, 4/4) |
| `transform-roots` 16,384 | 212 / 305 (0.69, 4/4) | 230 / 332 (0.69, 4/4) |
| `transform-shared` 16,384 | 248 / 295 (0.84, 4/4) | 305 / 356 (0.86, 4/4) |
| `ui-mixed` 64,000 | 529 / 852 (0.62, 4/4) | 513 / 842 (0.61, 4/4) |
| `uniform` 64,000 | 98 / 372 (0.26, 4/4) | 84 / 362 (0.23, 4/4) |
| `v3-natural` 64,000 | 1,308 / 1,841 (0.71, 4/4) | 892 / 1,453 (0.61, 4/4) |
| `v3-ui` 64,000 | 653 / 1,011 (0.65, 4/4) | 566 / 983 (0.58, 4/4) |

### Player loop, main set, worst sample (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 451 / 1,357 (0.33, 6/6) | 300 / 993 (0.30, 6/6) | 233 / 738 (0.32, 6/6) |
| `color-mixed` 64,000 | 1,197 / 1,623 (0.74, 6/6) | 823 / 1,222 (0.67, 6/6) | 835 / 838 (1.00, 2/6) |
| `delay-loop-cancel` 64,000 | 778 / 1,099 (0.71, 6/6) | 532 / 892 (0.60, 6/6) | 516 / 761 (0.68, 5/6) |
| `first-uniform` 64,000 | 171 / 1,065 (0.16, 6/6) | 124 / 661 (0.19, 6/6) | 148 / 808 (0.18, 6/6) |
| `interactive` 64,000 | 908 / 1,220 (0.74, 5/6) | 594 / 880 (0.67, 6/6) | 689 / 664 (1.04, 4/6) |
| `natural-end` 64,000 | 3,016 / 2,419 (1.25, 1/6) | 2,248 / 1,575 (1.43, 0/6) | 1,528 / 1,194 (1.28, 0/6) |
| `seek` 32,000 | 9,342 / 13,978 (0.67, 6/6) | 5,614 / 8,939 (0.63, 6/6) | 3,461 / 5,577 (0.62, 5/6) |
| `sequence` 32,000 | 4,201 / 7,526 (0.56, 6/6) | 2,112 / 5,387 (0.39, 6/6) | 1,483 / 3,214 (0.46, 6/6) |
| `transform-mixed` 16,384 | 630 / 855 (0.74, 6/6) | 501 / 921 (0.54, 5/6) | 575 / 751 (0.77, 6/6) |
| `transform-roots` 16,384 | 621 / 872 (0.71, 5/6) | 423 / 844 (0.50, 6/6) | 451 / 591 (0.76, 6/6) |
| `transform-shared` 16,384 | 554 / 841 (0.66, 6/6) | 413 / 617 (0.67, 6/6) | 456 / 677 (0.67, 6/6) |
| `ui-mixed` 64,000 | 745 / 968 (0.77, 5/6) | 586 / 826 (0.71, 5/6) | 675 / 654 (1.03, 4/6) |
| `uniform` 64,000 | 174 / 855 (0.20, 6/6) | 124 / 661 (0.19, 6/6) | 158 / 599 (0.26, 6/6) |
| `v3-natural` 64,000 | 5,546 / 3,352 (1.65, 0/6) | 3,400 / 2,210 (1.54, 0/6) | 2,423 / 1,530 (1.58, 0/6) |
| `v3-ui` 64,000 | 1,248 / 1,486 (0.84, 4/6) | 932 / 875 (1.07, 2/6) | 852 / 850 (1.00, 2/6) |

### Player loop, main set, first update after creation (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 1.59 / 0.72 (2.21, 0/6) | 1.21 / 0.56 (2.16, 0/6) | 0.82 / 0.47 (1.75, 0/6) |
| `color-mixed` 64,000 | 1.21 / 1.06 (1.14, 0/6) | 0.97 / 0.77 (1.26, 2/6) | 0.84 / 0.59 (1.43, 0/6) |
| `delay-loop-cancel` 64,000 | 2.63 / 0.76 (3.45, 0/6) | 2.63 / 0.60 (4.40, 0/6) | 1.84 / 0.49 (3.72, 0/6) |
| `first-uniform` 64,000 | 8.18 / 6.95 (1.18, 1/6) | 1.57 / 1.15 (1.36, 0/6) | 7.99 / 6.10 (1.31, 0/6) |
| `interactive` 64,000 | 2.71 / 0.68 (3.99, 0/6) | 2.49 / 0.54 (4.61, 0/6) | 1.68 / 0.53 (3.19, 0/6) |
| `natural-end` 64,000 | 2.17 / 0.86 (2.52, 0/6) | 1.99 / 0.63 (3.15, 0/6) | 1.49 / 0.53 (2.81, 0/6) |
| `seek` 32,000 | 3.42 / 5.81 (0.59, 6/6) | 2.43 / 3.84 (0.63, 6/6) | 1.81 / 2.57 (0.70, 6/6) |
| `sequence` 32,000 | 3.83 / 5.42 (0.71, 5/6) | 2.24 / 3.59 (0.62, 6/6) | 2.17 / 2.75 (0.79, 5/6) |
| `transform-mixed` 16,384 | 0.45 / 0.42 (1.06, 3/6) | 0.37 / 0.37 (1.01, 3/6) | 0.38 / 0.38 (1.00, 3/6) |
| `transform-roots` 16,384 | 0.72 / 0.67 (1.07, 3/6) | 0.78 / 0.72 (1.08, 1/6) | 0.60 / 0.70 (0.86, 5/6) |
| `transform-shared` 16,384 | 0.54 / 0.56 (0.96, 5/6) | 0.47 / 0.48 (0.97, 4/6) | 0.43 / 0.47 (0.92, 5/6) |
| `ui-mixed` 64,000 | 2.66 / 0.72 (3.69, 0/6) | 2.70 / 0.54 (4.97, 0/6) | 1.68 / 0.49 (3.41, 0/6) |
| `uniform` 64,000 | 1.49 / 0.74 (2.02, 1/6) | 1.21 / 0.63 (1.91, 0/6) | 0.81 / 0.48 (1.68, 0/6) |
| `v3-natural` 64,000 | 1.21 / 1.05 (1.15, 1/6) | 0.91 / 0.80 (1.14, 1/6) | 0.74 / 0.60 (1.23, 3/6) |
| `v3-ui` 64,000 | 1.07 / 0.72 (1.48, 0/6) | 0.84 / 0.62 (1.35, 1/6) | 0.73 / 0.57 (1.29, 1/6) |

### Player loop, main set, creation plus first update (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 8.07 / 13.08 (0.62, 6/6) | 4.25 / 10.71 (0.40, 6/6) | 3.69 / 5.92 (0.62, 6/6) |
| `color-mixed` 64,000 | 29.08 / 18.35 (1.58, 0/6) | 17.01 / 15.05 (1.13, 0/6) | 7.73 / 6.96 (1.11, 0/6) |
| `delay-loop-cancel` 64,000 | 10.85 / 14.53 (0.75, 6/6) | 6.14 / 11.88 (0.52, 6/6) | 4.67 / 6.31 (0.74, 6/6) |
| `first-uniform` 64,000 | 22.90 / 36.79 (0.62, 6/6) | 12.68 / 18.56 (0.68, 6/6) | 24.30 / 31.66 (0.77, 6/6) |
| `interactive` 64,000 | 12.30 / 15.37 (0.80, 6/6) | 6.44 / 12.44 (0.52, 6/6) | 5.21 / 6.41 (0.81, 6/6) |
| `natural-end` 64,000 | 9.84 / 15.98 (0.62, 6/6) | 5.16 / 12.12 (0.43, 6/6) | 4.69 / 6.12 (0.77, 6/6) |
| `seek` 32,000 | 12.44 / 24.78 (0.50, 6/6) | 9.68 / 21.39 (0.45, 6/6) | 7.91 / 11.82 (0.67, 6/6) |
| `sequence` 32,000 | 13.46 / 23.63 (0.57, 6/6) | 9.45 / 22.09 (0.43, 6/6) | 8.81 / 12.96 (0.68, 6/6) |
| `transform-mixed` 16,384 | 7.13 / 6.20 (1.15, 0/6) | 4.05 / 4.67 (0.87, 4/6) | 3.14 / 4.12 (0.76, 5/6) |
| `transform-roots` 16,384 | 4.99 / 5.30 (0.94, 2/6) | 3.73 / 4.43 (0.84, 5/6) | 2.27 / 2.84 (0.80, 4/6) |
| `transform-shared` 16,384 | 4.17 / 5.19 (0.80, 4/6) | 3.10 / 4.34 (0.72, 5/6) | 1.55 / 2.59 (0.60, 4/6) |
| `ui-mixed` 64,000 | 12.61 / 15.72 (0.80, 5/6) | 7.19 / 11.56 (0.62, 6/6) | 4.83 / 6.52 (0.74, 4/6) |
| `uniform` 64,000 | 7.86 / 12.94 (0.61, 6/6) | 4.26 / 10.28 (0.41, 6/6) | 1.91 / 3.76 (0.51, 6/6) |
| `v3-natural` 64,000 | 25.43 / 20.84 (1.22, 1/6) | 17.54 / 15.79 (1.11, 2/6) | 7.29 / 6.92 (1.05, 2/6) |
| `v3-ui` 64,000 | 20.18 / 17.34 (1.16, 0/6) | 11.55 / 14.39 (0.80, 4/6) | 5.19 / 6.99 (0.74, 4/6) |

### What these results do and do not show

- In the player loop MeatMotion's frame median is shorter in all but two rows, by the largest margins in sequences, seeks, churn and uniform tweens (0.19–0.64× LitMotion's at 32,000 and 64,000), and in every row of the odd and small sets. With two job workers for both libraries it is shorter in every 64,000-tween row.
- **MeatMotion is slower** in these places:
  - **64,000 Vector3 tweens** that end and are recreated (`v3-natural`: frame median 1.07× on IL2CPP and 1.00–1.02× with the manual dispatcher on IL2CPP and CoreCLR; worst frame 1.54–1.65×) or that loop with delays on CoreCLR (`v3-ui`: 1.03×, and 1.11× for 1,000 of them with the manual dispatcher). Creating the replacements of ending tweens takes MeatMotion longer than LitMotion.
  - With two job workers, 256 Transform tweens of mixed kinds (`transform-mixed`: 1.10–1.11×) and 256 UI-like Vector3 tweens on CoreCLR (1.11×).
  - **The first update after creation**: MeatMotion builds its pages there, work LitMotion does when it creates a tween. At 64,000 tweens it takes 1.1–1.5× LitMotion's first update for value tweens and 1.7–5.2× for float tweens, most for tweens with delays, loops, callbacks or awaiters. Creation plus the first update is shorter than LitMotion's in most rows; it is longer for 64,000 Color and Vector3 tweens (`color-mixed` 1.11–1.58×, `v3-natural` 1.05–1.22×, `v3-ui` 1.16× on Mono), for Transform tweens of mixed kinds on Mono (1.15–1.20×), and for 256 tweens with a loop callback or a closure (2–6×). In rows of 2 to 256 tweens it can also be several times LitMotion's when the row is the first in its process to use a code path, which costs MeatMotion 0.1–0.7 ms once (for example 0.2 ms for the first Vector3 tween update on CoreCLR and Mono).
  - **Managed memory**: 64,000 value tweens hold 1.3–1.6× LitMotion's managed memory while they run (`mem_managed_B`, for example 14.5 / 10.4 MB for `color-mixed` on CoreCLR) and 1.6–2.0× after they are cancelled (`after_managed_B`): MeatMotion keeps the values of a world's value tweens in arrays by slot and keeps those arrays. For float tweens with callbacks or awaiters the world grows by up to 4 MB at 64,000 tweens, where LitMotion's storage had already grown in an earlier row: these columns depend on the workload order.
- MeatMotion marks its per-tick dispatchers `AggressiveOptimization`: without it, CoreCLR ran them unoptimized for the first second or more of a player loop (`first-uniform`, the first workload of each launch, took 658 µs instead of 85 µs). The page write loops are left to tiered compilation, whose profile-guided devirtualization of the setter calls they depend on.
- The manual-dispatcher rows include LitMotion's dictionary lookup on creation; the player-loop rows do not. Rows with a ratio within a few percent, or won in fewer than all rounds, are close: on this machine a 64,000-tween row can move by 10–30% between launches of the same build, and rerunning can flip them.
- These are microbenchmarks of the update call and the workload's own calls, not whole game frames: rendering and other engine work are not included.

## Run it

1. Open this folder with Unity 6000.7 (it references the package at `../../src/MeatMotion/Assets/MeatMotion` and LitMotion `a0bc456` from GitHub).
2. `./build.ps1 -Editor <path to Unity.exe>` builds `Build-Mono2x`, `Build-IL2CPP` and `Build-CoreCLR`.
3. `./run.sh runs/mine` (Git Bash) runs every mode and set; it takes about two hours.
4. `python summarize.py runs/mine` writes `runs/mine/summary.csv`, checks that no launch, row or library is missing, and compares every value dump. `python tables.py runs/mine/summary.csv` prints the tables above.

Environment variables of the player: `AUDIT_LIB` (meat or lit), `AUDIT_SET` (main, validation, odd, small), `AUDIT_LOOP`, `AUDIT_WORKERS`, `AUDIT_SEED`, `AUDIT_WARM` (s), `AUDIT_WARMFRAMES`, `AUDIT_FRAMES`, `AUDIT_DUMP` (folder), `AUDIT_ONLY` (workload names separated by `;`) and `AUDIT_N` (filters), `AUDIT_ALLOC` (allocation diagnostics on Mono and IL2CPP, which turns automatic GC off), `AUDIT_DIAG` (times each library's update apart from the workload's calls). `base`, `basew`, `meatw`, `tjob` and `tmain` select setter-only and job-based reference loops that are not part of the comparison.
