### Rows where MeatMotion is slower: frame median

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.34), `v3-ui` 64,000 (1.12) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.23), `v3-ui` 64,000 (1.03), `natural-end` 64,000 (1.03) | 3 of 49 (3 of 41): `v3-ui` 64,000 (1.16), `ui-mixed` 64,000 (1.06), `v3-natural` 64,000 (1.03) |
| loop, validation | 0 of 19 (0 of 18) | 4 of 19 (4 of 18): `natural-await` 64,000 (1.07), `natural-oncomplete` 64,000 (1.03), `natural-asyncawait` 64,000 (1.01), `ui-closure` 64,000 (1.00) | 3 of 19 (3 of 18): `ui-loopcallback` 64,000 (1.16), `ui-closure` 64,000 (1.15), `natural-oncomplete` 64,000 (1.03) |
| loop, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| loop, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| manual, main | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.25), `v3-ui` 64,000 (1.06), `transform-mixed` 16,384 (1.05) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.21), `v3-ui` 64,000 (1.05), `transform-mixed` 16,384 (1.01) | 4 of 49 (4 of 41): `v3-ui` 64,000 (1.33), `ui-mixed` 64,000 (1.04), `v3-natural` 64,000 (1.03), `interactive` 64,000 (1.02) |
| manual, validation | 2 of 19 (2 of 18): `natural-asyncawait` 64,000 (1.07), `natural-await` 64,000 (1.04) | 3 of 19 (3 of 18): `natural-await` 64,000 (1.04), `natural-oncomplete` 64,000 (1.04), `ui-closure` 64,000 (1.02) | 2 of 19 (2 of 18): `ui-loopcallback` 64,000 (1.15), `ui-closure` 64,000 (1.02) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 1 of 17 (1 of 16): `v3-ui` 1,000 (1.17) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| w2, main | — | 2 of 49 (2 of 41): `transform-mixed` 256 (1.09), `v3-ui` 256 (1.03) | 2 of 49 (2 of 41): `transform-mixed` 256 (1.11), `v3-ui` 256 (1.01) |

### Rows where MeatMotion is slower: p95 sample

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.45), `v3-ui` 64,000 (1.13) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.27), `natural-end` 64,000 (1.14), `v3-ui` 64,000 (1.00) | 4 of 49 (3 of 41): `v3-natural` 64,000 (1.27), `v3-ui` 64,000 (1.23), `churn` 256 (1.10), `ui-mixed` 64,000 (1.07) |
| loop, validation | 0 of 19 (0 of 18) | 2 of 19 (2 of 18): `natural-await` 64,000 (1.16), `natural-oncomplete` 64,000 (1.06) | 5 of 19 (5 of 18): `ui-closure` 64,000 (1.19), `ui-loopcallback` 64,000 (1.13), `natural-oncomplete` 64,000 (1.09), `natural-asyncawait` 64,000 (1.09), `natural-await` 64,000 (1.08) |
| loop, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| loop, small | 1 of 40 (1 of 32): `delay-loop-cancel` 15 (1.15) | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) |
| manual, main | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.32), `v3-ui` 64,000 (1.03) | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.22), `v3-ui` 64,000 (1.11) | 3 of 49 (3 of 41): `v3-ui` 64,000 (1.30), `v3-natural` 64,000 (1.16), `ui-mixed` 64,000 (1.06) |
| manual, validation | 1 of 19 (1 of 18): `natural-await` 64,000 (1.11) | 3 of 19 (3 of 18): `natural-await` 64,000 (1.07), `natural-oncomplete` 64,000 (1.04), `ui-closure` 64,000 (1.03) | 3 of 19 (3 of 18): `natural-await` 64,000 (1.17), `ui-loopcallback` 64,000 (1.16), `natural-asyncawait` 64,000 (1.09) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 2 of 40 (2 of 32): `v3-natural` 2 (1.22), `natural-end` 2 (1.09) |
| w2, main | — | 0 of 49 (0 of 41) | 1 of 49 (1 of 41): `transform-mixed` 256 (1.03) |

### Rows where MeatMotion is slower: worst sample

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 5 of 49 (5 of 41): `v3-natural` 64,000 (1.68), `v3-ui` 64,000 (1.18), `ui-mixed` 256 (1.09), `transform-shared` 16 (1.05), `transform-mixed` 16,384 (1.01) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.63), `natural-end` 64,000 (1.60), `color-mixed` 64,000 (1.05) | 5 of 49 (5 of 41): `v3-natural` 64,000 (1.59), `natural-end` 64,000 (1.19), `v3-ui` 64,000 (1.19), `interactive` 256 (1.06), `interactive` 64,000 (1.03) |
| loop, validation | 2 of 19 (2 of 18): `natural-asyncawait` 4,096 (3.78), `natural-await` 64,000 (1.06) | 3 of 19 (3 of 18): `natural-closure` 4,096 (4.39), `natural-await` 64,000 (1.43), `natural-oncomplete` 64,000 (1.22) | 6 of 19 (6 of 18): `natural-closure` 4,096 (2.68), `natural-await` 64,000 (1.35), `ui-loopcallback` 64,000 (1.18), `natural-oncomplete` 64,000 (1.15), `ui-closure` 64,000 (1.13), `natural-asyncawait` 64,000 (1.03) |
| loop, odd | 1 of 17 (1 of 16): `v3-natural` 5,000 (1.20) | 1 of 17 (1 of 16): `v3-ui` 15 (1.82) | 0 of 17 (0 of 16) |
| loop, small | 3 of 40 (3 of 32), 1 tie: `v3-natural` 2 (2.15), `delay-loop-cancel` 15 (1.20), `natural-end` 2 (1.17) | 4 of 40 (4 of 32): `delay-loop-cancel` 15 (2.07), `natural-end` 2 (1.91), `v3-natural` 2 (1.27), `v3-ui` 12 (1.07) | 6 of 40 (6 of 32): `v3-natural` 2 (1.38), `ui-mixed` 12 (1.22), `natural-end` 2 (1.20), `delay-loop-cancel` 8 (1.19), `v3-natural` 12 (1.08), `ui-mixed` 24 (1.03) |
| manual, main | 5 of 49 (5 of 41): `v3-natural` 64,000 (1.39), `natural-end` 64,000 (1.13), `v3-ui` 64,000 (1.08), `interactive` 64,000 (1.07), `v3-natural` 4,096 (1.01) | 3 of 49 (3 of 41): `v3-natural` 64,000 (1.75), `natural-end` 64,000 (1.20), `v3-ui` 64,000 (1.09) | 5 of 49 (5 of 41): `v3-natural` 64,000 (1.63), `natural-end` 64,000 (1.18), `v3-ui` 64,000 (1.16), `interactive` 64,000 (1.11), `ui-mixed` 64,000 (1.05) |
| manual, validation | 2 of 19 (2 of 18): `ui-loopcallback` 64,000 (1.12), `natural-asyncawait` 64,000 (1.07) | 3 of 19 (3 of 18): `natural-await` 64,000 (1.34), `natural-oncomplete` 64,000 (1.24), `natural-asyncawait` 64,000 (1.17) | 5 of 19 (5 of 18): `natural-asyncawait` 4,096 (1.67), `natural-await` 64,000 (1.23), `natural-oncomplete` 64,000 (1.12), `ui-loopcallback` 64,000 (1.12), `natural-asyncawait` 64,000 (1.00) |
| manual, odd | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) | 0 of 17 (0 of 16) |
| manual, small | 0 of 40 (0 of 32) | 0 of 40 (0 of 32) | 1 of 40 (1 of 32): `v3-natural` 2 (1.07) |
| w2, main | — | 2 of 49 (2 of 41): `v3-natural` 64,000 (1.33), `natural-end` 64,000 (1.02) | 1 of 49 (1 of 41): `v3-natural` 64,000 (1.11) |

### Rows where MeatMotion is slower: creation plus first update

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 7 of 49 (7 of 41): `color-mixed` 64,000 (1.92), `v3-natural` 64,000 (1.65), `v3-ui` 64,000 (1.26), `v3-ui` 4,096 (1.11), `transform-mixed` 4,096 (1.10), `transform-mixed` 16,384 (1.05) … | 4 of 49 (3 of 41): `color-mixed` 64,000 (1.92), `v3-natural` 64,000 (1.41), `color-mixed` 4,096 (1.33), `first-uniform` 64,000 (1.03) | 3 of 49 (3 of 41), 1 tie: `color-mixed` 64,000 (3.49), `v3-natural` 64,000 (2.55), `transform-roots` 16 (1.12) |
| loop, validation | 4 of 19 (4 of 18): `ui-loopcallback` 256 (3.32), `ui-closure` 256 (2.10), `natural-oncomplete` 256 (1.88), `ui-loopcallback` 64,000 (1.08) | 1 of 19 (0 of 18): `first-uniform` 64,000 (1.17) | 4 of 19 (4 of 18): `ui-loopcallback` 256 (5.20), `ui-closure` 256 (1.90), `natural-oncomplete` 256 (1.66), `natural-closure` 256 (1.19) |
| loop, odd | 4 of 17 (4 of 16): `v3-ui` 5,000 (2.46), `ui-mixed` 1,000 (1.82), `v3-natural` 5,000 (1.08), `v3-ui` 1,000 (1.04) | 2 of 17 (1 of 16): `v3-ui` 5,000 (1.31), `first-uniform` 64,000 (1.04) | 4 of 17 (4 of 16): `v3-ui` 5,000 (4.07), `ui-mixed` 1,000 (1.88), `v3-ui` 15 (1.27), `v3-natural` 15 (1.08) |
| loop, small | 11 of 40 (11 of 32): `v3-ui` 2 (9.78), `v3-ui` 15 (1.89), `ui-mixed` 15 (1.21), `v3-natural` 4 (1.20), `v3-ui` 12 (1.15), `v3-ui` 4 (1.12) … | 9 of 40 (8 of 32): `v3-ui` 15 (1.60), `v3-ui` 2 (1.28), `v3-natural` 12 (1.19), `v3-ui` 12 (1.11), `v3-natural` 4 (1.11), `v3-natural` 8 (1.09) … | 10 of 40 (10 of 32): `v3-ui` 2 (18.25), `v3-ui` 15 (2.27), `v3-natural` 8 (1.67), `v3-ui` 12 (1.53), `natural-end` 8 (1.39), `v3-natural` 15 (1.34) … |
| manual, main | 17 of 49 (17 of 41): `color-mixed` 64,000 (1.83), `v3-natural` 64,000 (1.63), `v3-ui` 64,000 (1.58), `v3-ui` 4,096 (1.51), `transform-mixed` 16,384 (1.39), `transform-mixed` 4,096 (1.23) … | 3 of 49 (3 of 41): `color-mixed` 64,000 (1.55), `v3-natural` 64,000 (1.23), `color-mixed` 4,096 (1.12) | 10 of 49 (9 of 41): `color-mixed` 64,000 (3.28), `v3-natural` 64,000 (2.33), `churn` 256 (1.25), `v3-ui` 64,000 (1.23), `transform-shared` 16,384 (1.12), `transform-mixed` 16,384 (1.05) … |
| manual, validation | 7 of 19 (7 of 18): `ui-loopcallback` 256 (3.41), `ui-closure` 256 (2.02), `natural-oncomplete` 256 (2.01), `ui-loopcallback` 64,000 (1.34), `ui-loopcallback` 4,096 (1.20), `ui-closure` 4,096 (1.12) … | 0 of 19 (0 of 18) | 4 of 19 (4 of 18): `ui-loopcallback` 256 (6.04), `natural-oncomplete` 256 (2.41), `ui-closure` 256 (2.04), `ui-loopcallback` 64,000 (1.01) |
| manual, odd | 6 of 17 (6 of 16): `v3-ui` 5,000 (2.50), `ui-mixed` 1,000 (1.78), `v3-ui` 1,000 (1.20), `v3-natural` 5,000 (1.19), `ui-mixed` 5,000 (1.13), `v3-natural` 1,000 (1.00) | 1 of 17 (1 of 16): `v3-ui` 5,000 (1.18) | 2 of 17 (2 of 16): `v3-ui` 5,000 (3.96), `ui-mixed` 1,000 (2.13) |
| manual, small | 7 of 40 (7 of 32), 1 tie: `v3-ui` 2 (7.34), `v3-ui` 15 (1.82), `v3-ui` 8 (1.10), `v3-natural` 12 (1.04), `v3-natural` 15 (1.03), `v3-natural` 8 (1.02) … | 2 of 40 (2 of 32): `v3-ui` 15 (1.08), `v3-ui` 2 (1.02) | 6 of 40 (6 of 32): `v3-ui` 2 (15.92), `v3-ui` 15 (2.30), `ui-mixed` 2 (1.54), `delay-loop-cancel` 15 (1.46), `v3-natural` 8 (1.41), `natural-end` 8 (1.25) |
| w2, main | — | 4 of 49 (4 of 41): `transform-roots` 16 (1.50), `color-mixed` 64,000 (1.36), `v3-natural` 64,000 (1.26), `color-mixed` 4,096 (1.10) | 11 of 49 (10 of 41): `color-mixed` 64,000 (3.20), `transform-roots` 16 (2.47), `v3-natural` 64,000 (2.33), `churn` 256 (1.47), `interactive` 256 (1.25), `transform-shared` 16,384 (1.10) … |

### Rows where MeatMotion is slower: first update after creation

"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (`first-uniform`, `uniform`, `churn`).

| Mode, set | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| loop, main | 26 of 49 (24 of 41): `v3-natural` 64,000 (9.43), `delay-loop-cancel` 64,000 (6.87), `interactive` 64,000 (6.53), `ui-mixed` 64,000 (6.52), `v3-ui` 64,000 (6.13), `color-mixed` 64,000 (5.93) … | 19 of 49 (19 of 41): `color-mixed` 64,000 (7.04), `v3-ui` 64,000 (5.68), `v3-natural` 64,000 (4.74), `delay-loop-cancel` 64,000 (4.16), `interactive` 64,000 (3.29), `ui-mixed` 64,000 (3.10) … | 16 of 49 (16 of 41): `color-mixed` 64,000 (16.89), `v3-natural` 64,000 (8.59), `v3-ui` 64,000 (3.73), `ui-mixed` 64,000 (3.11), `interactive` 64,000 (2.81), `delay-loop-cancel` 64,000 (2.37) … |
| loop, validation | 18 of 19 (18 of 18): `ui-loopcallback` 64,000 (6.91), `ui-closure` 64,000 (4.44), `ui-closure` 256 (3.94), `natural-oncomplete` 64,000 (3.27), `natural-asyncawait` 64,000 (3.17), `natural-await` 64,000 (2.88) … | 5 of 19 (5 of 18): `ui-loopcallback` 64,000 (2.99), `ui-closure` 64,000 (2.53), `ui-closure` 4,096 (1.16), `ui-loopcallback` 4,096 (1.14), `natural-closure` 64,000 (1.01) | 7 of 19 (7 of 18): `ui-closure` 256 (4.10), `ui-loopcallback` 64,000 (2.82), `ui-closure` 64,000 (2.07), `ui-loopcallback` 256 (1.47), `natural-await` 64,000 (1.19), `natural-asyncawait` 64,000 (1.12) … |
| loop, odd | 8 of 17 (8 of 16): `v3-ui` 5,000 (11.20), `ui-mixed` 1,000 (5.66), `ui-mixed` 5,000 (3.17), `v3-natural` 5,000 (2.19), `ui-mixed` 100 (1.60), `natural-end` 5,000 (1.56) … | 4 of 17 (4 of 16): `v3-ui` 5,000 (4.76), `v3-natural` 5,000 (1.74), `ui-mixed` 5,000 (1.26), `ui-mixed` 1,000 (1.00) | 7 of 17 (7 of 16): `v3-ui` 5,000 (12.66), `ui-mixed` 1,000 (6.12), `v3-ui` 15 (1.92), `v3-natural` 15 (1.39), `v3-natural` 5,000 (1.33), `ui-mixed` 100 (1.15) … |
| loop, small | 18 of 40 (18 of 32): `v3-ui` 2 (17.94), `v3-ui` 15 (1.62), `ui-mixed` 15 (1.43), `v3-ui` 4 (1.37), `delay-loop-cancel` 8 (1.33), `v3-natural` 15 (1.33) … | 9 of 40 (9 of 32): `v3-ui` 15 (1.84), `v3-ui` 2 (1.81), `v3-ui` 12 (1.61), `v3-natural` 12 (1.61), `v3-natural` 4 (1.36), `v3-natural` 8 (1.36) … | 10 of 40 (10 of 32): `v3-ui` 2 (26.93), `v3-ui` 12 (1.91), `v3-natural` 15 (1.77), `v3-natural` 4 (1.64), `v3-ui` 15 (1.62), `v3-natural` 8 (1.52) … |
| manual, main | 23 of 49 (21 of 41): `interactive` 64,000 (9.01), `ui-mixed` 64,000 (8.92), `v3-ui` 64,000 (7.88), `delay-loop-cancel` 64,000 (6.81), `v3-natural` 64,000 (6.75), `color-mixed` 64,000 (5.85) … | 17 of 49 (17 of 41): `color-mixed` 64,000 (7.23), `v3-natural` 64,000 (7.10), `v3-ui` 64,000 (6.89), `transform-mixed` 16,384 (4.80), `delay-loop-cancel` 64,000 (4.58), `interactive` 64,000 (4.34) … | 12 of 49 (12 of 41): `color-mixed` 64,000 (16.60), `v3-natural` 64,000 (8.30), `v3-ui` 64,000 (4.11), `interactive` 64,000 (3.41), `ui-mixed` 64,000 (3.18), `transform-mixed` 16,384 (2.66) … |
| manual, validation | 13 of 19 (13 of 18): `ui-loopcallback` 64,000 (9.12), `ui-closure` 64,000 (8.99), `ui-closure` 256 (4.00), `natural-await` 64,000 (2.68), `natural-oncomplete` 64,000 (2.61), `natural-asyncawait` 64,000 (2.53) … | 4 of 19 (4 of 18): `ui-closure` 64,000 (4.98), `ui-loopcallback` 64,000 (4.09), `ui-closure` 4,096 (1.18), `ui-loopcallback` 4,096 (1.07) | 4 of 19 (4 of 18): `ui-closure` 256 (9.64), `ui-closure` 64,000 (3.01), `ui-loopcallback` 64,000 (2.69), `ui-loopcallback` 256 (1.21) |
| manual, odd | 7 of 17 (7 of 16): `v3-ui` 5,000 (12.07), `ui-mixed` 1,000 (5.26), `ui-mixed` 5,000 (3.00), `v3-natural` 5,000 (1.97), `natural-end` 5,000 (1.22), `natural-end` 1,000 (1.08) … | 3 of 17 (3 of 16): `v3-ui` 5,000 (4.56), `v3-natural` 5,000 (1.57), `ui-mixed` 5,000 (1.11) | 4 of 17 (4 of 16): `ui-mixed` 1,000 (14.15), `v3-ui` 5,000 (13.43), `v3-natural` 5,000 (1.32), `ui-mixed` 5,000 (1.04) |
| manual, small | 7 of 40 (7 of 32): `v3-ui` 2 (11.76), `v3-natural` 12 (1.11), `v3-natural` 15 (1.09), `v3-ui` 8 (1.06), `v3-ui` 15 (1.05), `v3-natural` 8 (1.03) … | 7 of 40 (7 of 32): `v3-ui` 2 (1.51), `v3-ui` 15 (1.14), `v3-natural` 4 (1.08), `v3-natural` 12 (1.07), `v3-ui` 8 (1.06), `v3-ui` 4 (1.04) … | 3 of 40 (3 of 32): `v3-ui` 2 (24.59), `v3-natural` 8 (1.14), `v3-ui` 12 (1.05) |
| w2, main | — | 19 of 49 (19 of 41): `v3-natural` 64,000 (5.58), `color-mixed` 64,000 (5.02), `transform-mixed` 16,384 (4.07), `v3-ui` 64,000 (3.96), `transform-roots` 16 (3.28), `color-mixed` 4,096 (3.23) … | 18 of 49 (18 of 41): `transform-roots` 16 (32.24), `color-mixed` 64,000 (13.60), `v3-natural` 64,000 (6.35), `v3-ui` 64,000 (3.06), `transform-mixed` 16,384 (2.39), `v3-natural` 4,096 (2.06) … |

### Player loop, main set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 274 / 759 (0.36, 6/6) | 206 / 538 (0.38, 6/6) | 152 / 395 (0.38, 6/6) |
| `color-mixed` 64,000 | 840 / 952 (0.88, 6/6) | 498 / 642 (0.78, 6/6) | 364 / 471 (0.77, 6/6) |
| `delay-loop-cancel` 64,000 | 569 / 687 (0.83, 5/6) | 381 / 527 (0.72, 6/6) | 337 / 415 (0.81, 6/6) |
| `first-uniform` 64,000 | 102 / 506 (0.20, 6/6) | 74 / 355 (0.21, 6/6) | 97 / 385 (0.25, 6/6) |
| `interactive` 64,000 | 553 / 679 (0.81, 6/6) | 419 / 511 (0.82, 5/6) | 421 / 437 (0.96, 4/6) |
| `natural-end` 64,000 | 1,066 / 1,266 (0.84, 6/6) | 867 / 842 (1.03, 2/6) | 576 / 661 (0.87, 5/6) |
| `seek` 32,000 | 3,669 / 8,727 (0.42, 6/6) | 1,946 / 4,216 (0.46, 6/6) | 976 / 2,862 (0.34, 6/6) |
| `sequence` 32,000 | 1,489 / 4,591 (0.32, 6/6) | 692 / 2,388 (0.29, 6/6) | 324 / 1,616 (0.20, 6/6) |
| `transform-mixed` 16,384 | 455 / 469 (0.97, 3/6) | 316 / 339 (0.93, 5/6) | 333 / 353 (0.94, 5/6) |
| `transform-roots` 16,384 | 285 / 412 (0.69, 6/6) | 195 / 335 (0.58, 6/6) | 192 / 350 (0.55, 6/6) |
| `transform-shared` 16,384 | 358 / 470 (0.76, 6/6) | 232 / 322 (0.72, 6/6) | 279 / 380 (0.73, 6/6) |
| `ui-mixed` 64,000 | 536 / 573 (0.94, 4/6) | 409 / 424 (0.96, 5/6) | 395 / 374 (1.06, 3/6) |
| `uniform` 64,000 | 103 / 507 (0.20, 6/6) | 74 / 360 (0.21, 6/6) | 97 / 304 (0.32, 6/6) |
| `v3-natural` 64,000 | 2,217 / 1,652 (1.34, 0/6) | 1,517 / 1,231 (1.23, 0/6) | 926 / 899 (1.03, 2/6) |
| `v3-ui` 64,000 | 887 / 793 (1.12, 1/6) | 578 / 559 (1.03, 2/6) | 506 / 435 (1.16, 1/6) |

### Player loop, validation set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 106 / 509 (0.21, 6/6) | 74 / 360 (0.21, 6/6) | 97 / 347 (0.28, 6/6) |
| `natural-asyncawait` 64,000 | 1,990 / 2,163 (0.92, 6/6) | 1,691 / 1,673 (1.01, 2/6) | 895 / 924 (0.97, 6/6) |
| `natural-await` 64,000 | 1,198 / 1,318 (0.91, 4/6) | 983 / 919 (1.07, 1/6) | 640 / 649 (0.99, 3/6) |
| `natural-closure` 64,000 | 2,792 / 5,707 (0.49, 6/6) | 2,521 / 3,859 (0.65, 6/6) | 1,046 / 2,168 (0.48, 6/6) |
| `natural-oncomplete` 64,000 | 1,205 / 1,236 (0.98, 2/6) | 938 / 913 (1.03, 2/6) | 669 / 650 (1.03, 2/6) |
| `ui-closure` 64,000 | 1,166 / 1,252 (0.93, 5/6) | 1,010 / 1,008 (1.00, 5/6) | 560 / 486 (1.15, 0/6) |
| `ui-loopcallback` 64,000 | 550 / 596 (0.92, 5/6) | 443 / 461 (0.96, 3/6) | 459 / 397 (1.16, 0/6) |

### Player loop, odd set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 108 / 522 (0.21, 6/6) | 74 / 361 (0.21, 6/6) | 98 / 372 (0.26, 6/6) |
| `natural-end` 5,000 | 59 / 113 (0.52, 6/6) | 49 / 89 (0.55, 6/6) | 41 / 73 (0.56, 6/6) |
| `ui-mixed` 5,000 | 51 / 82 (0.63, 6/6) | 45 / 68 (0.66, 6/6) | 45 / 61 (0.73, 6/6) |
| `v3-natural` 5,000 | 81 / 124 (0.65, 6/6) | 55 / 95 (0.58, 6/6) | 43 / 75 (0.58, 6/6) |
| `v3-ui` 5,000 | 62 / 95 (0.65, 6/6) | 48 / 74 (0.65, 6/6) | 50 / 64 (0.78, 6/6) |

### Player loop, small set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `delay-loop-cancel` 48 | 2 / 2 (0.68, 6/6) | 1 / 2 (0.63, 6/6) | 1 / 2 (0.65, 6/6) |
| `first-uniform` 64,000 | 101 / 506 (0.20, 6/6) | 74 / 365 (0.20, 6/6) | 97 / 378 (0.26, 6/6) |
| `natural-end` 48 | 1 / 2 (0.52, 6/6) | 1 / 2 (0.47, 6/6) | 1 / 2 (0.56, 6/6) |
| `ui-mixed` 48 | 1 / 2 (0.52, 6/6) | 1 / 2 (0.50, 6/6) | 1 / 2 (0.58, 6/6) |
| `uniform` 48 | 0 / 2 (0.33, 6/6) | 0 / 1 (0.20, 6/6) | 0 / 1 (0.33, 6/6) |
| `v3-natural` 48 | 2 / 13 (0.11, 6/6) | 1 / 12 (0.08, 6/6) | 1 / 12 (0.08, 6/6) |
| `v3-ui` 48 | 2 / 11 (0.13, 6/6) | 1 / 10 (0.11, 6/6) | 1 / 10 (0.11, 6/6) |

### Manual dispatcher, main set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 299 / 686 (0.44, 6/6) | 219 / 535 (0.41, 6/6) | 153 / 362 (0.42, 6/6) |
| `color-mixed` 64,000 | 831 / 898 (0.92, 6/6) | 487 / 634 (0.77, 6/6) | 356 / 455 (0.78, 6/6) |
| `delay-loop-cancel` 64,000 | 547 / 669 (0.82, 6/6) | 389 / 519 (0.75, 6/6) | 340 / 385 (0.88, 5/6) |
| `first-uniform` 64,000 | 107 / 496 (0.22, 6/6) | 75 / 342 (0.22, 6/6) | 108 / 306 (0.35, 6/6) |
| `interactive` 64,000 | 574 / 619 (0.93, 6/6) | 410 / 469 (0.87, 6/6) | 430 / 420 (1.02, 2/6) |
| `natural-end` 64,000 | 1,084 / 1,115 (0.97, 4/6) | 891 / 902 (0.99, 3/6) | 564 / 638 (0.88, 6/6) |
| `seek` 32,000 | 1,991 / 3,664 (0.54, 6/6) | 956 / 1,650 (0.58, 6/6) | 517 / 998 (0.52, 6/6) |
| `sequence` 32,000 | 1,329 / 4,331 (0.31, 6/6) | 660 / 2,094 (0.32, 6/6) | 310 / 1,520 (0.20, 6/6) |
| `transform-mixed` 16,384 | 451 / 428 (1.05, 2/6) | 330 / 327 (1.01, 1/6) | 330 / 338 (0.98, 5/6) |
| `transform-roots` 16,384 | 275 / 419 (0.66, 6/6) | 193 / 307 (0.63, 6/6) | 189 / 324 (0.58, 5/6) |
| `transform-shared` 16,384 | 363 / 474 (0.76, 6/6) | 233 / 317 (0.73, 6/6) | 279 / 383 (0.73, 6/6) |
| `ui-mixed` 64,000 | 531 / 583 (0.91, 6/6) | 399 / 422 (0.94, 5/6) | 394 / 380 (1.04, 2/6) |
| `uniform` 64,000 | 105 / 514 (0.20, 6/6) | 75 / 354 (0.21, 6/6) | 107 / 297 (0.36, 6/6) |
| `v3-natural` 64,000 | 1,971 / 1,575 (1.25, 2/6) | 1,489 / 1,234 (1.21, 1/6) | 938 / 906 (1.03, 1/6) |
| `v3-ui` 64,000 | 906 / 851 (1.06, 1/6) | 547 / 520 (1.05, 1/6) | 565 / 426 (1.33, 1/6) |

### Manual dispatcher, validation set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 96 / 512 (0.19, 6/6) | 74 / 384 (0.19, 6/6) | 108 / 307 (0.35, 6/6) |
| `natural-asyncawait` 64,000 | 2,143 / 2,008 (1.07, 2/6) | 1,689 / 1,692 (1.00, 2/6) | 898 / 939 (0.96, 4/6) |
| `natural-await` 64,000 | 1,168 / 1,120 (1.04, 3/6) | 963 / 926 (1.04, 2/6) | 647 / 651 (0.99, 2/6) |
| `natural-closure` 64,000 | 2,906 / 5,731 (0.51, 6/6) | 2,528 / 3,810 (0.66, 6/6) | 1,051 / 2,123 (0.50, 6/6) |
| `natural-oncomplete` 64,000 | 1,191 / 1,242 (0.96, 4/6) | 933 / 898 (1.04, 3/6) | 650 / 678 (0.96, 3/6) |
| `ui-closure` 64,000 | 1,164 / 1,248 (0.93, 4/6) | 989 / 970 (1.02, 2/6) | 504 / 492 (1.02, 3/6) |
| `ui-loopcallback` 64,000 | 551 / 569 (0.97, 4/6) | 424 / 437 (0.97, 5/6) | 436 / 379 (1.15, 1/6) |

### Manual dispatcher, odd set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 105 / 510 (0.21, 6/6) | 75 / 354 (0.21, 6/6) | 108 / 302 (0.36, 6/6) |
| `natural-end` 5,000 | 61 / 107 (0.57, 6/6) | 49 / 105 (0.46, 6/6) | 41 / 72 (0.56, 6/6) |
| `ui-mixed` 5,000 | 51 / 81 (0.63, 6/6) | 45 / 78 (0.57, 6/6) | 45 / 62 (0.72, 6/6) |
| `v3-natural` 5,000 | 78 / 120 (0.65, 6/6) | 55 / 100 (0.55, 6/6) | 43 / 74 (0.58, 6/6) |
| `v3-ui` 5,000 | 61 / 93 (0.65, 6/6) | 53 / 72 (0.74, 6/6) | 48 / 63 (0.76, 6/6) |

### Manual dispatcher, small set, frame median (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `delay-loop-cancel` 48 | 1 / 2 (0.65, 6/6) | 1 / 2 (0.56, 6/6) | 1 / 1 (0.61, 6/6) |
| `first-uniform` 64,000 | 107 / 503 (0.21, 6/6) | 74 / 348 (0.21, 6/6) | 108 / 304 (0.35, 6/6) |
| `natural-end` 48 | 1 / 2 (0.49, 6/6) | 1 / 2 (0.44, 6/6) | 1 / 2 (0.48, 6/6) |
| `ui-mixed` 48 | 1 / 2 (0.51, 6/6) | 1 / 2 (0.54, 6/6) | 1 / 2 (0.57, 6/6) |
| `uniform` 48 | 0 / 1 (0.16, 6/6) | 0 / 1 (0.13, 6/6) | 0 / 1 (0.16, 6/6) |
| `v3-natural` 48 | 1 / 10 (0.13, 6/6) | 1 / 9 (0.09, 6/6) | 1 / 9 (0.08, 6/6) |
| `v3-ui` 48 | 1 / 8 (0.15, 6/6) | 1 / 8 (0.13, 6/6) | 1 / 7 (0.13, 6/6) |

### Two job workers, manual dispatcher, main set, frame median (µs)

| Workload | IL2CPP | CoreCLR |
|---|---|---|
| `churn` 64,000 | 212 / 519 (0.41, 4/4) | 150 / 368 (0.41, 4/4) |
| `color-mixed` 64,000 | 500 / 899 (0.56, 4/4) | 398 / 740 (0.54, 4/4) |
| `delay-loop-cancel` 64,000 | 416 / 756 (0.55, 4/4) | 369 / 654 (0.56, 4/4) |
| `first-uniform` 64,000 | 85 / 358 (0.24, 4/4) | 96 / 327 (0.29, 4/4) |
| `interactive` 64,000 | 598 / 926 (0.65, 4/4) | 569 / 860 (0.66, 4/4) |
| `natural-end` 64,000 | 894 / 1,235 (0.72, 4/4) | 574 / 1,030 (0.56, 4/4) |
| `seek` 32,000 | 1,050 / 1,447 (0.73, 4/4) | 514 / 994 (0.52, 4/4) |
| `sequence` 32,000 | 627 / 1,338 (0.47, 4/4) | 361 / 977 (0.37, 4/4) |
| `transform-mixed` 16,384 | 304 / 400 (0.76, 4/4) | 314 / 431 (0.73, 4/4) |
| `transform-roots` 16,384 | 214 / 276 (0.77, 3/4) | 190 / 298 (0.64, 4/4) |
| `transform-shared` 16,384 | 233 / 292 (0.80, 4/4) | 280 / 358 (0.78, 4/4) |
| `ui-mixed` 64,000 | 563 / 879 (0.64, 4/4) | 547 / 825 (0.66, 4/4) |
| `uniform` 64,000 | 86 / 364 (0.24, 4/4) | 96 / 328 (0.29, 4/4) |
| `v3-natural` 64,000 | 1,497 / 1,721 (0.87, 4/4) | 1,018 / 1,378 (0.74, 4/4) |
| `v3-ui` 64,000 | 627 / 1,023 (0.61, 4/4) | 614 / 933 (0.66, 4/4) |

### Player loop, main set, worst sample (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 424 / 1,429 (0.30, 6/6) | 355 / 1,043 (0.34, 6/6) | 232 / 707 (0.33, 6/6) |
| `color-mixed` 64,000 | 1,261 / 1,452 (0.87, 5/6) | 1,008 / 960 (1.05, 2/6) | 732 / 774 (0.95, 3/6) |
| `delay-loop-cancel` 64,000 | 940 / 1,091 (0.86, 4/6) | 657 / 855 (0.77, 5/6) | 642 / 718 (0.89, 3/6) |
| `first-uniform` 64,000 | 183 / 875 (0.21, 6/6) | 124 / 650 (0.19, 6/6) | 183 / 687 (0.27, 6/6) |
| `interactive` 64,000 | 879 / 1,128 (0.78, 5/6) | 774 / 792 (0.98, 4/6) | 752 / 732 (1.03, 3/6) |
| `natural-end` 64,000 | 2,578 / 2,740 (0.94, 2/6) | 2,016 / 1,261 (1.60, 0/6) | 1,617 / 1,354 (1.19, 0/6) |
| `seek` 32,000 | 5,500 / 12,856 (0.43, 6/6) | 3,353 / 7,299 (0.46, 6/6) | 2,065 / 5,178 (0.40, 6/6) |
| `sequence` 32,000 | 2,546 / 6,539 (0.39, 6/6) | 1,490 / 4,065 (0.37, 6/6) | 896 / 3,078 (0.29, 6/6) |
| `transform-mixed` 16,384 | 804 / 796 (1.01, 2/6) | 645 / 657 (0.98, 4/6) | 689 / 756 (0.91, 3/6) |
| `transform-roots` 16,384 | 440 / 872 (0.51, 6/6) | 494 / 766 (0.64, 6/6) | 358 / 714 (0.50, 5/6) |
| `transform-shared` 16,384 | 571 / 1,093 (0.52, 6/6) | 408 / 591 (0.69, 6/6) | 371 / 781 (0.48, 6/6) |
| `ui-mixed` 64,000 | 887 / 1,102 (0.80, 5/6) | 722 / 843 (0.86, 4/6) | 619 / 652 (0.95, 3/6) |
| `uniform` 64,000 | 183 / 891 (0.21, 6/6) | 119 / 672 (0.18, 6/6) | 166 / 609 (0.27, 6/6) |
| `v3-natural` 64,000 | 5,275 / 3,145 (1.68, 0/6) | 3,778 / 2,312 (1.63, 0/6) | 2,670 / 1,683 (1.59, 0/6) |
| `v3-ui` 64,000 | 1,337 / 1,131 (1.18, 2/6) | 939 / 942 (1.00, 3/6) | 942 / 789 (1.19, 2/6) |

### Player loop, main set, allocation per frame (B, CoreCLR only)

| Workload | CoreCLR |
|---|---|
| `churn` 64,000 | 0 / 1 (0.00, 6/6) |
| `color-mixed` 64,000 | 0 / 1 (0.00, 6/6) |
| `delay-loop-cancel` 64,000 | 0 / 1 (0.00, 6/6) |
| `first-uniform` 64,000 | 0 / 0 (1.00, 0/6) |
| `interactive` 64,000 | 0 / 0 (both 0) |
| `natural-end` 64,000 | 0 / 2 (0.00, 6/6) |
| `seek` 32,000 | 0 / 0 (both 0) |
| `sequence` 32,000 | 0 / 0 (both 0) |
| `transform-mixed` 16,384 | 0 / 0 (both 0) |
| `transform-roots` 16,384 | 0 / 0 (both 0) |
| `transform-shared` 16,384 | 0 / 0 (both 0) |
| `ui-mixed` 64,000 | 0 / 0 (both 0) |
| `uniform` 64,000 | 0 / 0 (both 0) |
| `v3-natural` 64,000 | 0 / 2 (0.00, 6/6) |
| `v3-ui` 64,000 | 0 / 0 (both 0) |

### Player loop, main set, first update after creation (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 1.43 / 0.73 (1.94, 0/6) | 0.32 / 0.54 (0.59, 6/6) | 0.22 / 0.47 (0.47, 6/6) |
| `color-mixed` 64,000 | 5.84 / 0.98 (5.93, 0/6) | 5.79 / 0.82 (7.04, 0/6) | 10.58 / 0.63 (16.89, 0/6) |
| `delay-loop-cancel` 64,000 | 5.08 / 0.74 (6.87, 0/6) | 2.68 / 0.64 (4.16, 0/6) | 1.22 / 0.51 (2.37, 0/6) |
| `first-uniform` 64,000 | 3.56 / 6.93 (0.51, 6/6) | 0.39 / 1.12 (0.35, 6/6) | 4.90 / 6.10 (0.80, 6/6) |
| `interactive` 64,000 | 4.48 / 0.69 (6.53, 0/6) | 1.86 / 0.57 (3.29, 0/6) | 1.37 / 0.49 (2.81, 0/6) |
| `natural-end` 64,000 | 2.47 / 0.83 (2.98, 0/6) | 0.47 / 0.66 (0.70, 6/6) | 0.57 / 0.48 (1.18, 1/6) |
| `seek` 32,000 | 2.49 / 5.65 (0.44, 6/6) | 1.71 / 3.46 (0.49, 6/6) | 1.56 / 2.46 (0.64, 6/6) |
| `sequence` 32,000 | 2.41 / 5.64 (0.43, 6/6) | 1.70 / 3.43 (0.50, 6/6) | 1.66 / 2.83 (0.59, 6/6) |
| `transform-mixed` 16,384 | 1.18 / 0.45 (2.65, 0/6) | 1.00 / 0.39 (2.55, 0/6) | 0.69 / 0.37 (1.89, 0/6) |
| `transform-roots` 16,384 | 1.09 / 0.70 (1.56, 0/6) | 1.01 / 0.75 (1.34, 0/6) | 0.80 / 0.66 (1.21, 1/6) |
| `transform-shared` 16,384 | 0.96 / 0.59 (1.62, 0/6) | 0.73 / 0.45 (1.63, 0/6) | 0.62 / 0.47 (1.34, 0/6) |
| `ui-mixed` 64,000 | 4.37 / 0.67 (6.52, 0/6) | 1.85 / 0.60 (3.10, 0/6) | 1.37 / 0.44 (3.11, 0/6) |
| `uniform` 64,000 | 1.41 / 0.74 (1.91, 0/6) | 0.31 / 0.54 (0.57, 6/6) | 0.22 / 0.43 (0.50, 6/6) |
| `v3-natural` 64,000 | 9.63 / 1.02 (9.43, 0/6) | 3.96 / 0.84 (4.74, 0/6) | 5.07 / 0.59 (8.59, 0/6) |
| `v3-ui` 64,000 | 4.42 / 0.72 (6.13, 0/6) | 3.45 / 0.61 (5.68, 0/6) | 2.23 / 0.60 (3.73, 0/6) |

### Player loop, main set, creation plus first update (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `churn` 64,000 | 8.06 / 13.15 (0.61, 6/6) | 3.70 / 10.48 (0.35, 6/6) | 3.54 / 6.03 (0.59, 6/6) |
| `color-mixed` 64,000 | 35.85 / 18.68 (1.92, 0/6) | 28.29 / 14.73 (1.92, 0/6) | 24.21 / 6.94 (3.49, 0/6) |
| `delay-loop-cancel` 64,000 | 14.01 / 14.75 (0.95, 6/6) | 6.53 / 11.42 (0.57, 6/6) | 3.76 / 5.62 (0.67, 6/6) |
| `first-uniform` 64,000 | 32.59 / 36.99 (0.88, 6/6) | 19.00 / 18.47 (1.03, 2/6) | 25.03 / 31.93 (0.78, 6/6) |
| `interactive` 64,000 | 14.49 / 15.73 (0.92, 5/6) | 6.23 / 11.90 (0.52, 6/6) | 4.76 / 6.93 (0.69, 6/6) |
| `natural-end` 64,000 | 10.14 / 15.39 (0.66, 6/6) | 3.96 / 11.91 (0.33, 6/6) | 4.03 / 5.95 (0.68, 6/6) |
| `seek` 32,000 | 10.81 / 23.47 (0.46, 6/6) | 8.04 / 22.65 (0.35, 6/6) | 7.24 / 11.20 (0.65, 6/6) |
| `sequence` 32,000 | 10.77 / 24.25 (0.44, 6/6) | 7.98 / 23.35 (0.34, 6/6) | 8.19 / 13.10 (0.63, 6/6) |
| `transform-mixed` 16,384 | 6.35 / 6.07 (1.05, 0/6) | 4.32 / 4.80 (0.90, 4/6) | 3.30 / 3.82 (0.86, 4/6) |
| `transform-roots` 16,384 | 4.37 / 4.90 (0.89, 5/6) | 3.48 / 4.38 (0.79, 5/6) | 2.13 / 2.56 (0.83, 3/6) |
| `transform-shared` 16,384 | 4.01 / 4.88 (0.82, 5/6) | 3.17 / 4.01 (0.79, 5/6) | 1.52 / 2.41 (0.63, 5/6) |
| `ui-mixed` 64,000 | 14.40 / 15.15 (0.95, 5/6) | 6.24 / 11.17 (0.56, 6/6) | 4.69 / 5.72 (0.82, 5/6) |
| `uniform` 64,000 | 8.01 / 12.71 (0.63, 6/6) | 3.57 / 10.40 (0.34, 6/6) | 1.35 / 3.53 (0.38, 6/6) |
| `v3-natural` 64,000 | 33.74 / 20.48 (1.65, 0/6) | 22.73 / 16.06 (1.41, 1/6) | 16.84 / 6.60 (2.55, 2/6) |
| `v3-ui` 64,000 | 21.57 / 17.12 (1.26, 0/6) | 12.73 / 14.20 (0.90, 2/6) | 5.49 / 6.42 (0.86, 3/6) |

### Player loop, validation set, worst sample (µs)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 162 / 852 (0.19, 6/6) | 178 / 618 (0.29, 6/6) | 170 / 632 (0.27, 6/6) |
| `natural-asyncawait` 64,000 | 5,570 / 7,813 (0.71, 4/6) | 5,077 / 7,741 (0.66, 6/6) | 15,054 / 14,672 (1.03, 2/6) |
| `natural-await` 64,000 | 2,818 / 2,648 (1.06, 1/6) | 2,337 / 1,630 (1.43, 0/6) | 1,481 / 1,094 (1.35, 0/6) |
| `natural-closure` 64,000 | 7,465 / 10,018 (0.75, 6/6) | 5,672 / 7,335 (0.77, 6/6) | 8,573 / 9,316 (0.92, 6/6) |
| `natural-oncomplete` 64,000 | 2,849 / 3,158 (0.90, 4/6) | 2,127 / 1,750 (1.22, 1/6) | 1,509 / 1,310 (1.15, 1/6) |
| `ui-closure` 64,000 | 1,714 / 1,756 (0.98, 3/6) | 1,399 / 1,401 (1.00, 2/6) | 882 / 780 (1.13, 2/6) |
| `ui-loopcallback` 64,000 | 950 / 1,181 (0.80, 4/6) | 767 / 902 (0.85, 4/6) | 788 / 670 (1.18, 2/6) |

### Player loop, validation set, allocation per frame (B, CoreCLR only)

| Workload | CoreCLR |
|---|---|
| `first-uniform` 64,000 | 0 / 0 (1.00, 0/6) |
| `natural-asyncawait` 64,000 | 179,260 / 179,269 (1.00, 4/6) |
| `natural-await` 64,000 | 0 / 2 (0.00, 6/6) |
| `natural-closure` 64,000 | 82,153 / 82,155 (1.00, 6/6) |
| `natural-oncomplete` 64,000 | 0 / 2 (0.00, 6/6) |
| `ui-closure` 64,000 | 0 / 0 (both 0) |
| `ui-loopcallback` 64,000 | 0 / 0 (both 0) |

### Player loop, validation set, first update after creation (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 3.59 / 6.76 (0.53, 6/6) | 0.37 / 1.12 (0.33, 6/6) | 4.80 / 6.03 (0.80, 6/6) |
| `natural-asyncawait` 64,000 | 2.47 / 0.78 (3.17, 0/6) | 0.46 / 0.64 (0.73, 6/6) | 0.57 / 0.51 (1.12, 0/6) |
| `natural-await` 64,000 | 2.47 / 0.86 (2.88, 0/6) | 0.45 / 0.58 (0.78, 6/6) | 0.57 / 0.48 (1.19, 1/6) |
| `natural-closure` 64,000 | 2.86 / 1.57 (1.82, 0/6) | 1.26 / 1.25 (1.01, 3/6) | 0.59 / 0.64 (0.92, 4/6) |
| `natural-oncomplete` 64,000 | 2.46 / 0.75 (3.27, 0/6) | 0.46 / 0.57 (0.80, 6/6) | 0.57 / 0.54 (1.06, 2/6) |
| `ui-closure` 64,000 | 5.03 / 1.13 (4.44, 0/6) | 2.55 / 1.01 (2.53, 0/6) | 1.52 / 0.73 (2.07, 0/6) |
| `ui-loopcallback` 64,000 | 4.44 / 0.64 (6.91, 0/6) | 1.82 / 0.61 (2.99, 0/6) | 1.34 / 0.47 (2.82, 0/6) |

### Player loop, validation set, creation plus first update (ms)

| Workload | Mono2x | IL2CPP | CoreCLR |
|---|---|---|---|
| `first-uniform` 64,000 | 29.15 / 36.63 (0.80, 6/6) | 21.48 / 18.36 (1.17, 1/6) | 24.78 / 30.90 (0.80, 6/6) |
| `natural-asyncawait` 64,000 | 36.77 / 47.70 (0.77, 6/6) | 27.15 / 41.93 (0.65, 6/6) | 11.14 / 15.29 (0.73, 5/6) |
| `natural-await` 64,000 | 11.44 / 16.73 (0.68, 6/6) | 5.66 / 12.12 (0.47, 6/6) | 3.52 / 6.01 (0.59, 6/6) |
| `natural-closure` 64,000 | 19.37 / 25.16 (0.77, 6/6) | 14.89 / 23.45 (0.63, 6/6) | 3.31 / 5.83 (0.57, 6/6) |
| `natural-oncomplete` 64,000 | 11.94 / 15.33 (0.78, 6/6) | 4.89 / 11.25 (0.44, 6/6) | 2.77 / 4.53 (0.61, 6/6) |
| `ui-closure` 64,000 | 22.48 / 24.64 (0.91, 5/6) | 15.26 / 21.97 (0.69, 6/6) | 5.14 / 6.43 (0.80, 5/6) |
| `ui-loopcallback` 64,000 | 16.30 / 15.12 (1.08, 0/6) | 7.16 / 11.27 (0.64, 6/6) | 4.91 / 6.07 (0.81, 5/6) |

