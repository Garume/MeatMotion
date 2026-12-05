<!-- ja -->
## 2本のTweenをまとめてキャンセルする

`using MeatMotion;` を追加します。画面を閉じるときに、その画面が登録したハンドルだけを停止する用途に使えます。

<!-- en -->
## Cancel two tweens together

Add `using MeatMotion;`. Collect the motions owned by one screen and stop them together when it closes.

<!-- code -->
```csharp
var group = new CompositeMotionHandle();
using var world = new MotionWorld();
var first = MMotion.Create(0f, 1f, 1f).WithScheduler(world)
    .RunWithoutBinding().AddTo(group);
var second = MMotion.Create(1f, 0f, 1f).WithScheduler(world)
    .RunWithoutBinding().AddTo(group);
group.Cancel();
```
