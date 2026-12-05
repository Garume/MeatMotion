# 完了待ちとキャンセル

Tweenを最後まで再生する操作と、その終了を待つ処理は別々に制御できます。画面を閉じるときに「待機だけやめる」か「再生も止める」かに応じてAPIを選びます。

## 再生中に待機を始めた場合

| 待ち方 | 通常の完了 | 待機中にTweenをCancelしたとき |
| --- | --- | --- |
| `await handle` | 後続処理へ進む | 後続処理へ進む |
| `await handle.ToValueTask()` | 後続処理へ進む | OperationCanceledException |
| `await handle.ToAwaitable()` | 後続処理へ進む | OperationCanceledException |
| `yield return handle.ToYieldInstruction()` | ハンドルが非アクティブになると再開 | 非アクティブになると再開 |

`Preserve()` したTweenは終端後もアクティブであり得ます。コルーチン版は `IsActive()` を繰り返し確認するので、通常のハンドルと保持中のハンドルを混同しないでください。既に非アクティブなハンドルからValueTaskやAwaitableを取得した場合は、正常完了済みの待機になります。[ハンドルの寿命](api:MotionHandle) · [待機APIの宣言](api:MotionHandleExtensions)

## 待機用トークンをキャンセルした場合

再生中のTweenに対して作成した待機では、トークンのキャンセルによって待機がキャンセルされます。Tweenに何をするかはCancelBehaviorで指定します。

| CancelBehavior | Tweenへの操作 |
| --- | --- |
| None | 再生を続ける |
| Cancel | 現在値でキャンセルを試みる |
| Complete | 終端での完了を試みる。無限ループは完了できない |

次のメソッドは、呼び出し元が待機をやめるときもTweenを動かし続けます。通常の完了ならtrue、呼び出し元のトークンをキャンセルしたらfalseを返します。Tween自体が別の場所からキャンセルされた場合の例外は呼び出し元に伝わります。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using MeatMotion;

public static class MotionWaitExample
{
    public static async ValueTask<bool> WaitWhileOpen(
        MotionHandle motion, CancellationToken screenClosed)
    {
        try
        {
            await motion.ToValueTask(CancelBehavior.None, screenClosed);
            return true;
        }
        catch (OperationCanceledException) when (screenClosed.IsCancellationRequested)
        {
            return false;
        }
    }
}
```

Tween自体がキャンセルされたときにも待機を正常終了させたい場合は、`cancelAwaitOnMotionCanceled` をfalseにするオーバーロードを使います。この引数は待機用トークンのキャンセルとは別に働きます。[ToValueTaskのオーバーロード](api:MotionHandleExtensions#ToValueTask) · [CancelBehaviorの選択肢](api:CancelBehavior)
