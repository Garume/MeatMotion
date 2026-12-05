<!-- ja -->
## 設定を保存して2回使う

`using MeatMotion;` を追加します。Bindの前に設定を取り出せば、ハンドルの寿命が独立したTweenをいくつでも作れます。

<!-- en -->
## Reuse the same settings

Add `using MeatMotion;`. Capture settings before binding to create multiple independently controlled motions.

<!-- code -->
```csharp
using var world = new MotionWorld();
using var builder = MMotion.Create(0f, 10f, 1f).WithScheduler(world).AsMotionBuilder();
var settings = builder.ToMotionSettings();
float a = 0f, b = 0f;
var first = MMotion.Create(settings).Bind(v => a = v);
MMotion.Create(settings).Bind(v => b = v);
first.Cancel();
world.Tick(0.5);
```
