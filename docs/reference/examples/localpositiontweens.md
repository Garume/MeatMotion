<!-- ja -->
## 座標バッチを手動更新する

`using MeatMotion;` と `using UnityEngine;` を追加し、対象のMonoBehaviourに置きます。開始座標から2単位右へ動かす例です。

<!-- en -->
## Tick a position batch

Add `using MeatMotion;` and `using UnityEngine;` and put this inside the target MonoBehaviour. The destination is two units to the right of the current local position.

<!-- code -->
```csharp
var start = transform.localPosition;
using var positions = new LocalPositionTweens();
positions.Add(transform, start + Vector3.right * 2f, 1f, Easing.Linear);
positions.Tick(0.5);
```
