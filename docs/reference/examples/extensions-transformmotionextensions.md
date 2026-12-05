<!-- ja -->
## 他の軸を保ってローカルXだけを動かす

`using MeatMotion;`、`using MeatMotion.Extensions;`、`using UnityEngine;` を追加し、対象のMonoBehaviourのメソッド内に置きます。

<!-- en -->
## Change local X while preserving Y and Z

Add `using MeatMotion;`, `using MeatMotion.Extensions;` and `using UnityEngine;`. Place the code inside the target MonoBehaviour.

<!-- code -->
```csharp
transform.localPosition = new Vector3(0f, 2f, 3f);
using var world = new MotionWorld();
MMotion.Create(0f, 8f, 1f).WithScheduler(world)
    .BindToLocalPositionX(transform);
world.Tick(0.5);
```
