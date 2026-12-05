<!-- ja -->
## 2つの時計を独立して進める

`using MeatMotion;` を追加します。片方のworldだけにTickを呼ぶと、もう片方の値は初期値のままです。

<!-- en -->
## Drive two clocks independently

Add `using MeatMotion;`. Ticking one world leaves the other world's value at its starting point.

<!-- code -->
```csharp
float a = 0f, b = 0f;
using var first = new MotionWorld();
using var second = new MotionWorld();
MMotion.Create(0f, 1f, 1f).WithScheduler(first).Bind(v => a = v);
MMotion.Create(0f, 1f, 1f).WithScheduler(second).Bind(v => b = v);
first.Tick(0.5);
```
