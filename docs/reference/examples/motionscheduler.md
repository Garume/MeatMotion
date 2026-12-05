<!-- ja -->
## UIをゲームの時間倍率から切り離す

`using MeatMotion;` を追加します。フェードの残り時間がTime.timeScaleに左右されないようにUpdateIgnoreTimeScaleを選びます。不要になったらハンドルをキャンセルできます。

<!-- en -->
## Animate UI while the game is paused

Add `using MeatMotion;`. Select UpdateIgnoreTimeScale for a fade that should keep playing while Time.timeScale is zero.

<!-- code -->
```csharp
float alpha = 0f;
var fade = MMotion.Create(0f, 1f, 0.25f)
    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
    .Bind(v => alpha = v);
```
