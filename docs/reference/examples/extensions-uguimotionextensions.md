<!-- ja -->
## CanvasGroupの透明度を変える

対象にCanvasGroupを付け、MonoBehaviourから実行します。`using MeatMotion;`、`using MeatMotion.Extensions;`、`using UnityEngine;` と、独自asmdefの場合は `MeatMotion.UI` の参照を追加します。

<!-- en -->
## Fade a CanvasGroup

Attach a CanvasGroup to the target GameObject. In a MonoBehaviour, import `MeatMotion`, `MeatMotion.Extensions` and `UnityEngine`. Add `MeatMotion.UI` if using an assembly definition.

<!-- code -->
```csharp
var group = gameObject.GetComponent<CanvasGroup>();
var fade = MMotion.Create(0f, 1f, 0.4f)
    .BindToAlpha(group).AddTo(gameObject);
```
