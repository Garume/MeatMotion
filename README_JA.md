# <img src="docs/assets/mark.webp" alt="" height="44"> MeatMotion

**LitMotion互換のAPIで書ける、速くてシークできるUnity用Tweenライブラリ。**

v0.1.0 · [MITライセンス](LICENSE) · [English](README.md) · 日本語 · [APIリファレンス](docs/README.md#api-reference) · [LitMotionからの移行](docs/GUIDE.ja.md#既存プロジェクトの移行) · [ベンチマーク](benchmarks/TweenComparison/README.md)

<img src="docs/assets/sequence-seek.gif" alt="移動・フェード・縮小のシーケンスを一度再生したあと、1つのハンドルの sequence.Time を設定して前後にシークする様子。タイムラインにAppend・Join・Insertの区間と現在の時刻が表示される。" width="100%">

MeatMotionはUnity 6.3以降向けの独立したTweenライブラリです。たとえばメニューの移動とフェードを重ね、親ハンドルの `Time` を指定して、演出の途中の状態を確認できます。

## Cubeを動かす

1. UnityのPackage Managerで **＋ → Install package from git URL** を選び、`https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion` を入力します。クローンしたソースから入れる場合は、**Install package from disk** で `src/MeatMotion/Assets/MeatMotion/package.json` を選びます。
2. 下のコードを `MoveCube.cs` に保存し、CubeにアタッチしてPlayを押します。ローカルX座標が0から5まで0.4秒で動きます。

```csharp
using MeatMotion;
using MeatMotion.Extensions;
using UnityEngine;

public sealed class MoveCube : MonoBehaviour
{
    void Start()
    {
        MMotion.Create(0f, 5f, 0.4f)
            .BindToLocalPositionX(transform)
            .AddTo(gameObject);
    }
}
```

## シーケンス

`Append` は前の区間の後に、`Join` は直前の区間と同時にTweenを開始します。`Insert` で指定するのはシーケンス先頭からの秒数です。Unity Hubで `src/MeatMotion` を開き、**Tools → MeatMotion → Sequence Preview** を選ぶと、2.5秒の例をスライダーで動かせます。[シーケンスの例](docs/pages/sequence.md)

## 性能

64,000個のfloatを更新したとき、描画を含むフレーム時間の中央値はMeatMotionが **1.727 ms**、LitMotion 2.0.2が **2.292 ms** でした。同じ件数のTweenを一括で生成・バインドする時間は、それぞれ4.946 msと11.565 msです。

<picture>
  <source media="(max-width: 640px)" srcset="docs/assets/tween-benchmarks-mobile.png">
  <img src="docs/assets/tween-benchmarks.png" alt="7ライブラリの更新・生成時間を比較した6つの棒グラフ。全数値はリンク先の比較表に掲載。" width="100%">
</picture>

Unity 6000.6.5f1のWindows x64 Mono Release Playerを3回起動して計測しました。2026年12月6日にDevelopmentビルドからReleaseビルドに切り替えて測り直しており、それより前のREADMEの数値はDevelopmentビルドのものです。更新の4項目は描画を含み、TransformにはMeatMotionの座標専用バッチを使いました。比較した更新31項目すべてと生成2項目で、MeatMotionが最短でした。[全項目の比較と起動別のfloat更新時間](docs/pages/benchmark.md)

Unity 6.3の別試験で独立したTransformを16個動かしたところ、手動更新1回はMeatMotionが0.34 µs、LitMotionが0.96 µsでした。数個のUIを動かす用途なら、この差だけで既存のTweenを移行する理由は薄いです。

## LitMotionを使っている場合

`LMotion` を `MMotion` に置き換え、usingとasmdefの参照先をMeatMotionに変更します。画面ごとに切り替えられます。ひとつのシーケンスとその子Tween、ハンドルは同じライブラリにそろえてください。

互換性の基準はLitMotion 2.0.2です。多くのコードは名前空間の変更だけで移行でき、一部の型は名前が変わり、floatの生成は戻り値の型が異なります。Unity 6000.3.29f1で移植した上流テスト149件が通りました。同じフレームに別のTweenをsetterからシークすると挙動が変わります。Prefabなどに保存された旧型名の自動移行も未検証です。[移行手順と既知の差](docs/GUIDE.ja.md#既存プロジェクトの移行)

## ソース構成

| ディレクトリ | 内容 |
| --- | --- |
| [UPMパッケージ](src/MeatMotion/Assets/MeatMotion) | Runtime、Editor、任意の外部連携、パッケージ単体のテスト |
| [Unityプロジェクト](src/MeatMotion) | 実行できるサンプルとシーケンスのプレビュー |
| [比較プロジェクト](benchmarks/TweenComparison) | テスト、比較対象の版、測定手順 |
| [ドキュメント](docs) | Markdown原稿と静的サイトのビルド |

[パッケージ設計](docs/ARCHITECTURE.md) · [実装・APIガイド](docs/GUIDE.ja.md)
