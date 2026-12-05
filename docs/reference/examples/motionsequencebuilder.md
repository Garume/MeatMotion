<!-- ja -->
## 同じプロパティを順に更新する

`using MeatMotion;` を追加します。1秒で4に達し、0.5秒待ったあと1秒かけて0に戻ります。親の時刻を2秒にすると値は2です。

<!-- en -->
## Animate one property in two stages

Add `using MeatMotion;`. Move to 4 in one second, wait for half a second, then move back over one second. At t = 2 the value is 2.

<!-- code -->
```csharp
float value = 0f;
using var world = new MotionWorld();
var first = MMotion.Create(0f, 4f, 1f).WithScheduler(world)
    .Bind(v => value = v);
var back = MMotion.Create(4f, 0f, 1f).WithScheduler(world)
    .WithImmediateBind(false).Bind(v => value = v);
var parent = LSequence.Create()
    .Append(first).AppendInterval(0.5f).Append(back)
    .Run(clock => clock.WithScheduler(world));
parent.Time = 2.0;
```
