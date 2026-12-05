<!-- ja -->
## 小数部分を切り捨ててカウンターを更新する

`using MeatMotion;` を追加します。0から5への線形補間の半分は2.5です。ToZeroでカウンターには2が入ります。

<!-- en -->
## Truncate an integer counter

Add `using MeatMotion;`. Halfway from 0 to 5 the interpolated value is 2.5. ToZero writes 2 to the counter.

<!-- code -->
```csharp
int counter = 0;
using var world = new MotionWorld();
MMotion.Create(0, 5, 1f).WithRoundingMode(RoundingMode.ToZero)
    .WithScheduler(world).Bind(v => counter = v);
world.Tick(0.5);
```
