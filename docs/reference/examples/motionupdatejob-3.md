<!-- ja -->
## 1件のfloatをJobで評価する

`using MeatMotion;`、`using MeatMotion.Adapters;`、`using Unity.Collections;`、`using Unity.Jobs;` を追加します。1件分の出力と完了リストを確保し、Jobの完了を待ってから結果4を読み取ります。

<!-- en -->
## Evaluate a float in a job

Add `using MeatMotion;`, `using MeatMotion.Adapters;`, `using Unity.Collections;` and `using Unity.Jobs;`. Reserve output and retirement capacity for one entry and complete the job before reading the result of 4.

<!-- code -->
```csharp
using var motions = new NativeArray<MotionUpdateJob<float, NoOptions, FloatMotionAdapter>.Motion>(
    1, Allocator.TempJob);
using var output = new NativeArray<float>(1, Allocator.TempJob);
using var retired = new NativeList<int>(1, Allocator.TempJob);
var entries = motions;
entries[0] = new MotionUpdateJob<float, NoOptions, FloatMotionAdapter>.Motion(0f, 8f, 1f);
var job = new MotionUpdateJob<float, NoOptions, FloatMotionAdapter>
{
    Motions = motions, Output = output, CompletedIndexList = retired.AsParallelWriter(),
    DeltaTime = 0.5, UnscaledDeltaTime = 0.5, RealDeltaTime = 0.5
};
job.Schedule(1, 1).Complete();
float value = output[0];
```
