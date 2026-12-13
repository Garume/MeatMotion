# MeatMotion.Bulk

このブランチで最適化した Tween は `MeatMotion.Bulk.LMotion` から作成できます。
型ごとの件数と補間処理に応じて、ライブラリがメインスレッドでの計算と並列ジョブを切り替えます。
アプリ側で件数のしきい値を指定する必要はありません。

## Unity で試す

Unity 6.3 以降の検証用プロジェクトで、Package Manager の追加メニューからローカルの tarball を選びます。
このブランチでは、次の2つを用意できます。同じアセンブリを含むため、どちらか一方を使います。

| パッケージ | 内容 |
| --- | --- |
| `com.garume.meat-motion-bulk` | このガイドの Tween とソースジェネレーター。従来の MMotion の初期化処理は入りません。 |
| `com.garume.meat-motion` | このブランチの同梱版。従来の MMotion と Bulk の両方を含みます。 |

手元で単体版を作る場合は、Git でチェックアウトしたリポジトリのルートから Python 3.10 以降で実行します。
出力された `dist/com.garume.meat-motion-bulk-*.tgz` を選んでください。

```powershell
py -B tools/pack_bulk.py dist
```

同梱版をソースから読み込む場合は、ローカルパッケージの追加で `src/MeatMotion/Assets/MeatMotion/package.json` を選びます。
既存のプロジェクトに同じパッケージ名の別バージョンがある場合は、プロジェクトのコピーで試してください。

独自の asmdef を使う場合は `MeatMotion.Bulk` を参照します。
`CanvasGroup` と `Graphic` の拡張メソッドを使うには、uGUI をインストールして `MeatMotion.Bulk.UI` も参照します。

## オブジェクトを拡大する

次のコードを `ScaleIn.cs` として保存し、GameObject に追加します。
有効になったときにスケールを 0.9 から 1 に変え、無効になったときに再生中の Tween をキャンセルします。

```csharp
using MeatMotion.Bulk;
using MeatMotion.Bulk.Extensions;
using UnityEngine;

public sealed class ScaleIn : MonoBehaviour
{
    MotionHandle motion;

    void OnEnable()
    {
        motion = LMotion.Create(Vector3.one * 0.9f, Vector3.one, 0.2f)
            .WithEase(Ease.OutCubic)
            .BindToLocalScale(transform);
    }

    void OnDisable() => motion.TryCancel();
}
```

`Bind` は既定で初期値をその場で適用します。
初期値を次の更新まで反映したくない場合は、バインドの前に `WithImmediateBind(false)` を指定します。
`WithScheduler` を指定しなければ、既定の設定では Unity の Update で進みます。

## 値の反映先を指定する

| 反映先 | 値の型 | 拡張メソッド |
| --- | --- | --- |
| `Transform.position` | `Vector3` | `BindToPosition` |
| `Transform.localScale` | `Vector3` | `BindToLocalScale` |
| `RectTransform.anchoredPosition` | `Vector2` | `BindToAnchoredPosition` |
| `CanvasGroup.alpha` | `float` | `BindToAlpha` |
| `Graphic.color` | `Color` | `BindToColor` |

任意のプロパティには `Bind` で値を渡せます。
次の例では `CanvasGroup` の変数 `group` を引数で受け取るため、ラムダ式がローカル変数をキャプチャしません。

```csharp
LMotion.Create(0f, 1f, 0.2f)
    .WithEase(Ease.OutQuad)
    .Bind(group, static (alpha, target) => target.alpha = alpha)
    .AddTo(group);
```

## プロパティ専用の Play を生成する

同じフィールドやプロパティを繰り返しアニメーションさせる場合は、書き込み先を宣言しておくと、Unity がコンパイルするときに専用の `Play` メソッドが生成されます。
パッケージには Roslyn のソースジェネレーターが入っています。

たとえば、`MeatMotion.Bulk` を参照するアセンブリに次の `ScaleTween.cs` を置きます。

```csharp
using MeatMotion.Bulk;
using UnityEngine;

[GenerateTween(typeof(Transform), nameof(Transform.localScale))]
public readonly partial struct ScaleTween { }
```

`MonoBehaviour` のメソッドから呼び出すと、0.2秒で元の大きさに戻ります。

```csharp
MotionHandle handle = ScaleTween.Play(
    transform, Vector3.one * 0.9f, Vector3.one, 0.2f, Ease.OutCubic);
```

戻り値は `Bind` と同じ `MotionHandle` です。
`handle.TryCancel()` で中止でき、非同期メソッドでは `await handle` で完了を待てます。
初期値は `Play` の呼び出し中に反映されます。
次の例では、0.1秒待ってから1.2倍に拡大し、元の大きさに戻ったときに `Done` を出力します。

```csharp
var timing = new TweenTiming(0.2f, Ease.OutCubic, delay: 0.1f,
    loops: 2, loopType: LoopType.Yoyo);
var handle = ScaleTween.Play(transform, Vector3.one, Vector3.one * 1.2f,
    in timing, onComplete: () => Debug.Log("Done"));
```

`TweenTiming` の `immediateBind: false` で初期値の即時反映を止められます。
`Play` の `scheduler` に `ManualMotionDispatcher` の `Scheduler` を渡せば、コードから再生時間を進められます。

対象には参照型のインスタンスを使います。プロパティの setter またはフィールドに、宣言した構造体からアクセスできる必要があります。
値の型は `float`、`double`、`int`、`long`、`Vector2`、`Vector3`、`Vector4`、`Quaternion`、`Color`、`Rect` です。
色の各成分を組み合わせたい場合や、`AnimationCurve`、独自のアダプター、ループごとの通知を使う場合は `LMotion.Create` と `Bind` を使います。

同じ時計・値の型・アダプターで書き込み先の宣言がそろっていると、グループ全体にその書き込み処理を使えます。
別の宣言や通常の `Bind` を混ぜた場合は、グループが空になるまで各 Tween の書き込み処理を呼び出します。
いずれの場合もハンドルはそのまま使えます。

通常の `Bind` も、全件が1つの状態を受け取る同じデリゲートを使っていれば、呼び出し先をまとめて読み取ります。
たとえば上の `CanvasGroup` のように、キャプチャのない `static` ラムダ式を同じ場所から渡すと、この形を使えます。
Unity の Update で再生する場合、いずれも対象への書き込みはメインスレッドで1件ずつ行います。

| コンパイル時の診断 | 確認する箇所 |
| --- | --- |
| `MMT001` | 他の型の外側で、型引数のない `partial struct` を宣言します。`Play` と `GeneratedWriter` は生成するコードで使います。 |
| `MMT002` | 対象のクラスと、書き込み可能なインスタンスメンバーの名前やアクセス範囲を確認します。 |
| `MMT003` | 書き込み先の値が対応する型か確認します。 |

## 再生前に対象の配列を確保する

多くの Tween を同時に作り直す場合は、シーンの読み込み中に必要な容量を確保できます。次の例では `TweenStorage.Prepare()` を呼んだときに、Update で使う `float` の配列を確保します。

```csharp
using MeatMotion.Bulk;
using MeatMotion.Bulk.Adapters;

public static class TweenStorage
{
    public static void Prepare()
    {
        MotionScheduler.Update.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(1200);
    }
}
```

件数には、次の更新で取り除かれる終了済みの分も含めます。上の例は、1,000 件を動かしながら最大 200 件を入れ替える場合の目安です。実際の配列は指定した件数以上の大きさになります。小さい数を指定しても縮みません。

通常の Bind と生成した Play は同じ配列を使います。再生中は Update と UpdateIgnoreTimeScale、UpdateRealtime が共用し、FixedUpdate は別です。手動更新では `clock.Scheduler` を指定します。独自のスケジューラーを使う場合は、内部で処理を渡す先に容量を指定してください。

この呼び出しはメインスレッドで行います。通常の時間、値、書き込み先の配列を先に確保できます。初回の JIT コンパイルやジョブ用の領域、初めてコールバックや複数の状態を使うときの追加配列の確保は別に発生します。

## 初回の負荷を確認する

CoreCLR では、作成処理と、同じデリゲートや生成コードで値を書き込むループを初回から最適化してコンパイルします。
新しい型の組み合わせを初めて使うときは、コンパイルに時間がかかることがあります。
短い演出では、アプリを起動して初めて再生するときと、繰り返し再生するときの両方で負荷を確認してください。

## 独自スケジューラーの移行

`IMotionScheduler.Schedule` の引数を `ref MotionBuilder<…>` から `ref MotionScheduleRequest<…>` に変更しました。独自実装や、`Schedule` を直接呼ぶコードは書き換えが必要です。通常の `Bind`、生成した `Play`、`WithScheduler` の呼び出し方は変わりません。

新しい引数にはビルダーと書き込み先が入っています。設定を変える場合は `request.Builder` に変更を反映し、呼び出し中にリクエスト全体を次のスケジューラーへ渡します。次の例はイージングを変更します。

```csharp
using MeatMotion.Bulk;

public sealed class EaseScheduler : IMotionScheduler
{
    readonly IMotionScheduler inner;

    public EaseScheduler(IMotionScheduler inner) => this.inner = inner;

    public MotionHandle Schedule<TValue, TOptions, TAdapter>(
        ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        request.Builder = request.Builder.WithEase(Ease.OutQuad);
        return inner.Schedule(ref request);
    }
}
```

`new EaseScheduler(MotionScheduler.Update)` を `WithScheduler` に渡して使います。書き込み先や引数は `request` に付随するため、ビルダーだけを別に登録すると引き継げません。プールから借りた値の有効期間は登録中に限られるため、後で実行する目的でリクエストを保存しないでください。

## 既存コードとの関係

同梱版では従来の `MeatMotion.MMotion` も引き続き使えます。
両者はハンドルとスケジューラーを別々に管理するため、同じシーケンスには同じ名前空間の Tween を登録します。
LitMotion と併用するファイルでは、`LMotion` や `Ease` の名前が重複するので名前空間を明示してください。

この実装は [LitMotion のコミット 61a1992](https://github.com/annulusgames/LitMotion/tree/61a199226bffc2aa9645c9d6b266028381b0ac95) を基にしています。
手動更新である型を初めて登録するとき、登録前の時間はその Tween の再生時間に含めません。
`ManualMotionDispatcher.Reset()` で破棄したハンドルは、新しい Tween の操作には使えません。

## English

Use `MeatMotion.Bulk.LMotion` for the optimized implementation in this checkout.
The `ScaleIn.cs` example above works with Unity 6.3 or later.
Reference `MeatMotion.Bulk` from your assembly definition and add `MeatMotion.Bulk.UI` for the optional uGUI bindings.
The runtime chooses how to schedule each group automatically.
Run `py -B tools/pack_bulk.py dist` in a Git checkout to build the standalone `com.garume.meat-motion-bulk` tarball.
It contains the Bulk runtime and the source generator. The combined `com.garume.meat-motion` package from this branch also ships the older `MeatMotion.MMotion` API with its own handles and sequences.
Choose one package per project.

To generate a property-specific `Play` method, add the `ScaleTween.cs` declaration above to an assembly referencing `MeatMotion.Bulk`.
The package includes the compiler extension.
A generated call accepts the target, start and end values and either a duration or a `TweenTiming`.
It returns a normal `MotionHandle` and supports cancellation, seeking, completion callbacks and `await`.
Use the builder for custom curves, adapters or loop callbacks.

Custom schedulers now receive `ref MotionScheduleRequest<TValue, TOptions, TAdapter>` in `IMotionScheduler.Schedule`.
Update `request.Builder` to change settings, then pass the entire request to `inner.Schedule(ref request)` before returning.
Do not store a request for later playback. See the `EaseScheduler` example above.
Ordinary calls to `Bind`, `Play` and `WithScheduler` are unchanged.

On CoreCLR, Bulk requests full optimization on the first call to the creation methods and the shared write loop.
Measure the first playback as well as repeated playback, especially for short animations.

## Licenses

- [MeatMotion](LICENSE.md)
- [LitMotion, including the code adapted in Runtime/Bulk](Runtime/Bulk/LICENSE-LitMotion.md)
