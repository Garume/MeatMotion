<!-- ja -->
## テストで時刻を固定する

`using MeatMotion;` を追加します。Timeは絶対時刻、Updateは差分秒数です。この例では値が順に3、4になります。

<!-- en -->
## Set the clock in a test

Add `using MeatMotion;`. Time is absolute, while Update takes a delta in seconds. The two writes produce 3 then 4.

<!-- code -->
```csharp
float value = 0f;
var clock = new ManualMotionDispatcher();
MMotion.Create(0f, 10f, 1f).WithScheduler(clock.Scheduler)
    .Bind(v => value = v);
clock.Time = 0.3;
clock.Update(0.1);
clock.Reset();
```
