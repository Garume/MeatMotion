<!-- ja -->
## Unityのカーブをコピーして評価する

`using MeatMotion.Collections;`、`using Unity.Collections;`、`using UnityEngine;` を追加します。線形カーブの中点は0.5です。

<!-- en -->
## Sample a copy of an AnimationCurve

Add `using MeatMotion.Collections;`, `using Unity.Collections;` and `using UnityEngine;`. The linear curve evaluates to 0.5 at its midpoint.

<!-- code -->
```csharp
var source = AnimationCurve.Linear(0f, 0f, 1f, 1f);
using var curve = new NativeAnimationCurve(source, Allocator.Temp);
float middle = curve.Evaluate(0.5f);
```
