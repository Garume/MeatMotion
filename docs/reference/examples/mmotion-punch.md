<!-- ja -->
## 振動の終点を確認する

`using MeatMotion;` を追加します。第2引数は振幅です。この例は1秒後に開始値3に戻ります。

<!-- en -->
## Return to the starting value

Add `using MeatMotion;`. The second argument is the strength. This punch returns to its starting value of 3 at the end of its one-second duration.

<!-- code -->
```csharp
float value = 0f;
using var world = new MotionWorld();
var punch = MMotion.Punch.Create(3f, 2f, 1f)
    .WithFrequency(5).WithDampingRatio(1f)
    .WithScheduler(world).Bind(v => value = v);
punch.Complete();
```
