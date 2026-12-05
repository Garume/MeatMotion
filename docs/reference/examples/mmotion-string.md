<!-- ja -->
## FixedStringで文字列を補間する

`using MeatMotion;` と `using Unity.Collections;` を追加します。Completeで最終文字列を直ちに書き込みます。

<!-- en -->
## Tween a FixedString

Add `using MeatMotion;` and `using Unity.Collections;`. Complete writes the final text immediately.

<!-- code -->
```csharp
var result = new FixedString32Bytes();
var handle = MMotion.String.Create32Bytes(
    new FixedString32Bytes("A"), new FixedString32Bytes("DONE"), 1f)
    .Bind(v => result = v);
handle.Complete();
```
