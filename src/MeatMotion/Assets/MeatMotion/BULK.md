# MeatMotion.Bulk

このブランチで最適化した Tween は `MeatMotion.Bulk.LMotion` から作成できます。
型ごとの件数と補間処理に応じて、ライブラリがメインスレッドでの計算と並列ジョブを切り替えます。
アプリ側で件数のしきい値を指定する必要はありません。

## Unity で試す

Unity 6.3 以降のプロジェクトで Package Manager を開き、ローカルパッケージの追加からこのフォルダーの `package.json` を選びます。
リポジトリのルートから見たパスは `src/MeatMotion/Assets/MeatMotion/package.json` です。
tarball を使う場合はパッケージの追加メニューで手元の `.tgz` を選びます。
同じパッケージ名の別バージョンを使っているプロジェクトには、検証用のコピーを用意してください。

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

## 既存コードとの関係

従来の `MeatMotion.MMotion` も引き続き使えます。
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
The existing `MeatMotion.MMotion` API has its own handles and sequences.

## Licenses

- [MeatMotion](LICENSE.md)
- [LitMotion, including the code adapted in Runtime/Bulk](Runtime/Bulk/LICENSE-LitMotion.md)
