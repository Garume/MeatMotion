<!-- ja -->
## ValueTaskで完了を受け取る

`using MeatMotion;` を追加します。完了済みのハンドルを使うと、この例のValueTaskは同期的に終了します。通常のasyncメソッドではawaitできます。

<!-- en -->
## Wait for completion via ValueTask

Add `using MeatMotion;`. In this example completion resolves the ValueTask before its result is read. In an async method you can await the task.

<!-- code -->
```csharp
using var world = new MotionWorld();
var handle = MMotion.Create(0f, 1f, 1f).WithScheduler(world).RunWithoutBinding();
var wait = handle.ToValueTask();
handle.Complete();
wait.GetAwaiter().GetResult();
```
