<!-- ja -->
## 乱数シードを固定して揺らす

`using MeatMotion;` を追加します。手動でシークや比較を行うときはシードとモードをそろえます。

<!-- en -->
## Use a fixed shake seed

Add `using MeatMotion;`. Fix the seed and mode when comparing two shakes at the same time.

<!-- code -->
```csharp
float a = 0f, b = 0f;
using var world = new MotionWorld();
var first = MMotion.Shake.Create(2f, 0.5f, 1f)
    .WithShakeMode(ShakeMode.PerlinNoise).WithRandomSeed(7)
    .WithScheduler(world).Bind(v => a = v);
var second = MMotion.Shake.Create(2f, 0.5f, 1f)
    .WithShakeMode(ShakeMode.PerlinNoise).WithRandomSeed(7)
    .WithScheduler(world).Bind(v => b = v);
first.Time = second.Time = 0.35;
```
