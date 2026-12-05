<!-- ja -->
## 始点と終点を保存して再生する

`using MeatMotion;` を追加します。この設定から作成したTweenを0.5秒進めると、2と6の間の値4を書き込みます。

<!-- en -->
## Create a tween from a settings record

Add `using MeatMotion;`. Ticking the tween for half a second writes 4, halfway between 2 and 6.

<!-- code -->
```csharp
using var world = new MotionWorld();
var settings = new MotionSettings<float, NoOptions>
{
    StartValue = 2f, EndValue = 6f, Duration = 1f, Scheduler = world
};
float value = 0f;
MMotion.Create(settings).Bind(v => value = v);
world.Tick(0.5);
```
