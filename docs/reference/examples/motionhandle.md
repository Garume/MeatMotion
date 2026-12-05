<!-- ja -->
## シークして現在位置で止める

`using MeatMotion;` を追加します。1秒のTweenを0.75秒にシークすると値は6になります。Cancel後はworldを進めても値は6のままです。

<!-- en -->
## Seek and stop at the current value

Use `using MeatMotion;`. Seeking to 0.75 s writes 6. After cancellation, advancing the world leaves the value at 6.

<!-- code -->
```csharp
float value = 0f;
using var world = new MotionWorld();
var handle = MMotion.Create(0f, 8f, 1f)
    .WithScheduler(world)
    .Bind(v => value = v);
handle.Time = 0.75;
handle.Cancel();
world.Tick(0.1);
```
