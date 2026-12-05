<!-- ja -->
## 専用floatビルダーを使う

`using MeatMotion;` を追加します。floatリテラルを渡すとFloatMotionBuilderを取得できます。

<!-- en -->
## Use the native float builder

Add `using MeatMotion;`. Float endpoints select the FloatMotionBuilder overload.

<!-- code -->
```csharp
float volume = 1f;
using var world = new MotionWorld();
MMotion.Create(1f, 0f, 0.5f)
    .WithScheduler(world)
    .Bind(v => volume = v);
world.Tick(0.25);
```
