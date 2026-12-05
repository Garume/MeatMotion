<!-- ja -->
## 途中で切り替わる補間を定義する

`using MeatMotion;` を追加します。次の型をメソッドの外に定義し、呼び出し例はメソッド内に置きます。イーズ適用後の進捗が0.5に達した時点で終点へ切り替わります。

<!-- en -->
## Define a step adapter

Add `using MeatMotion;`. Declare the adapter outside the calling method. Its value switches to the endpoint once eased progress reaches 0.5.

<!-- code -->
```csharp
public struct StepAdapter : IMotionAdapter<float, NoOptions>
{
    public float Evaluate(ref float startValue, ref float endValue,
        ref NoOptions options, in MotionEvaluationContext context)
    {
        return context.Progress < 0.5f ? startValue : endValue;
    }
}
```

```csharp
using var world = new MotionWorld();
float value = 0f;
var handle = MMotion.Create<float, NoOptions, StepAdapter>(2f, 8f, 1f)
    .WithScheduler(world).Bind(v => value = v);
handle.Time = 0.25;
float before = value;
handle.Time = 0.5;
```
