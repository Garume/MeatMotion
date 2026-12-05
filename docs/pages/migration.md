# LitMotionからの移行

MeatMotionは独立実装です。LitMotionの `LMotion.Create` を `MMotion.Create` に変更します。Punch、Shake、Stringも `MMotion` から作成します。移行前に確認してほしい挙動がひとつあります。

**あるTweenのsetterから、同じフレームで後から更新される別のTweenをシークする場合、MeatMotionではシーク先にそのフレームの経過時間が加わります。** LitMotionは各Tweenの値を先に評価するため、setter内から別のハンドルを読み書きした結果が変わり得ます。この操作に依存する演出は移行前後の同じフレームで照合してください。

Unity 6000.3.29f1で次のコードを両方のライブラリで実行しました。最初のsetterが後続Tweenを1秒にシークし、同じ更新の終わりで `observed` はLitMotion 2.0.2が1.00秒、MeatMotion 0.1.0が1.25秒でした。LitMotionで試す場合は名前空間を切り替え、例の `MMotion` を `LMotion` に変更します。

```csharp
var clock = new ManualMotionDispatcher();
MotionHandle later = default;
MMotion.Create(0f, 4f, 4f).WithScheduler(clock.Scheduler)
    .WithImmediateBind(false).Bind(_ => later.Time = 1.0);
later = MMotion.Create(0f, 4f, 4f).WithScheduler(clock.Scheduler)
    .WithImmediateBind(false).Bind(_ => { });
clock.Update(0.25);
double observed = later.Time;
clock.Reset();
```

端点に `0f` と `1f` を渡すと、値型の `FloatMotionBuilder` が返ります。コピーは独立し、同じ設定で複数回Bindできます。条件分岐で設定を足すときは `builder = builder.WithLoops(3).WithOnLoopComplete(callback);` と戻り値を保存します。長さ0秒のfloatは時計が開始時刻を超えると完了します。コピー間で設定を共有する使い切りの汎用ビルダーが必要なら `.AsMotionBuilder()` を呼びます。整数の端点は整数補間になります。

## 画面単位で切り替える

MeatMotionを追加し、ひとつの画面でTweenを作成・保持・操作するコードをまとめて切り替えます。

```diff
-using LitMotion;
-using LitMotion.Extensions;
+using MeatMotion;
+using MeatMotion.Extensions;
```

本体のasmdef参照を `MeatMotion` に変更します。uGUI・TMPには `MeatMotion.UI`、Editor拡張には `MeatMotion.Editor`、UniTask・UniRx・R3には対応する `MeatMotion.Integrations.*` を参照します。GUIDで参照している場合はInspectorで選び直してください。

両パッケージは共存します。親シーケンスと子Tween、そのハンドルと手動更新のDispatcherは同じライブラリにそろえます。LitMotion型を公開するコンパイル済みDLLは、置き換えるまでLitMotionを必要とします。

## Prefabとシーン

`[SerializeReference]` に保存された旧型名の自動移行は未検証です。移行前の値を控え、切り替え後にアセットを開き直し、設定値と再生結果を照合してください。

拡張メソッドの `builder.BindToPosition(transform)` は同じ書き方で呼べます。静的呼び出しや `using static` では、たとえば `LitMotionTransformExtensions` を `TransformMotionExtensions` に変更します。PlayerLoopを型で調べるコードでは `LitMotionLoopRunners.LitMotionUpdate` を `MotionLoopRunners.Update` に変更してください。

## 照合した範囲

[LitMotion 2.0.2の固定コミット](https://github.com/annulusgames/LitMotion/tree/025805c510ea1fcab15c8c257a4eb13339b2ddc9)を基準に、多くのコードは名前空間の変更だけで移行できます。一部の型は名前が変わり、floatの生成は戻り値の型が異なります。Unity 6000.3.29f1で移植した上流テストはPlay Mode 147件・Edit Mode 2件が通っています。

