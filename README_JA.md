# <img src="docs/assets/mark.webp" alt="" height="44"> MeatMotion

> [!CAUTION]
> **お詫び申し上げます。MeatMotionにはベンチマークハックが含まれています。ベンチマークの数値に向けて調整したもので、実際のユースケース向けには最適化されていません。これは私たちの誤りです。**
>
> **MeatMotionは使用しないでください。このリポジトリとサイトに載せているベンチマークの数値、およびLitMotionなどより速いという主張は、どれも信頼できません。**

この作業ブランチには、LitMotion を基にした実験版 [MeatMotion.Bulk](src/MeatMotion/Assets/MeatMotion/BULK.md) が含まれます。
以下の `MMotion` の例と従来の測定値は、別の実装を対象にしています。

**LitMotion互換のAPIで書ける、シークできるUnity用Tweenライブラリ。**

[![OpenUPM version](https://img.shields.io/openupm/v/com.garume.meat-motion?label=openupm&color=blue)](https://openupm.com/packages/com.garume.meat-motion/)
[![OpenUPM downloads](https://img.shields.io/openupm/dm/com.garume.meat-motion?label=downloads)](https://openupm.com/packages/com.garume.meat-motion/)
[![GitHub stars](https://img.shields.io/github/stars/Garume/MeatMotion?style=flat)](https://github.com/Garume/MeatMotion/stargazers)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Unity](https://img.shields.io/badge/Unity-6.3%2B-000)
[![docs](https://img.shields.io/badge/docs-meatmotion.garume.work-341e2a)](https://meatmotion.garume.work)

v0.2.0 · [MITライセンス](LICENSE) · [English](README.md) · 日本語 · [APIリファレンス](docs/README.md#api-reference) · [LitMotionからの移行](docs/GUIDE.ja.md#既存プロジェクトの移行) · [ベンチマーク](benchmarks/TweenComparison/README.md)

<img src="docs/assets/sequence-seek.gif" alt="移動・フェード・縮小のシーケンスを一度再生したあと、1つのハンドルの sequence.Time を設定して前後にシークする様子。タイムラインにAppend・Join・Insertの区間と現在の時刻が表示される。" width="100%">

MeatMotionはUnity 6.3以降向けのTweenライブラリです。
メニューの移動とフェードを重ね、親ハンドルの `Time` を指定して演出の途中の状態を確認できます。

## MeatMotionを選ぶ理由

- **タイムラインを1つのハンドルが持つ。** `Append`、`Join`、`Insert` でシーケンスを組み、`sequence.Time` を設定すると全子Tweenが一斉にその時刻へ移ります。シーク、収録、UI演出の再生に使えます。
- **ページとBurstカーネル。** Tweenをページにまとめ、各タイムラインをBurstでコンパイルしたカーネルで計算します。件数が多いときはジョブのワーカースレッドで計算し、値はメインスレッドが書き込みます。
- **書き直しではなく移行。** APIの目標はLitMotion 2.0.2です。`LMotion` を `MMotion` に変えて名前空間を切り替えます。移植したテスト149件はすべて通り、既知の差は文書化しています。

## インストール

### OpenUPM（推奨）

`Packages/manifest.json` にスコープ付きレジストリを追加します。

```json
{
  "scopedRegistries": [
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.garume"]
    }
  ],
  "dependencies": {
    "com.garume.meat-motion": "0.2.0"
  }
}
```

`openupm add com.garume.meat-motion` でも追加できます。同じ手順は[OpenUPMのページ](https://openupm.com/packages/com.garume.meat-motion/)にもあります。

### Git URL

UnityのPackage Managerで **＋ → Install package from git URL** を選び、`https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion` を入力します。クローンしたソースから入れる場合は、**Install package from disk** で `src/MeatMotion/Assets/MeatMotion/package.json` を選びます。

## Cubeを動かす

下のコードを `MoveCube.cs` に保存し、CubeにアタッチしてPlayを押します。ローカルX座標が0から5まで0.4秒で動きます。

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

```csharp
var sequence = MSequence.Create();
sequence.Append(MMotion.Create(0f, 5f, 1f).BindToLocalPositionX(transform));
sequence.Insert(0.75f, MMotion.Create(1f, 0.4f, 0.75f).BindToLocalScaleX(transform));
var handle = sequence.Run();

handle.Time = 1.25; // 全子Tweenがその時刻へ移る
```

## 性能

> [!CAUTION]
> 以下の数値は、MeatMotionが合わせ込んだベンチマーク（ベンチマークハック）の結果です。実際の使用での性能を示すものではありません。MeatMotionを選ぶ根拠にしないでください。

64,000個のfloatを更新したとき、描画を含むフレーム時間の中央値はMeatMotionが **1.727 ms**、LitMotion 2.0.2が **2.292 ms** でした。容量とターゲットを事前に用意した条件で、同じ件数のTweenを一括で生成・バインドする時間は、それぞれ4.946 msと11.565 msです。何も用意せず両方を同じAPIで動かした場合は、UnityのPlayerLoopで、floatのTweenの生成はどのランタイムでもLitMotionより速く、Vector3・ColorのTweenと、MonoでのTransformのTweenの一部の項目では遅くなりました（最大1.6倍）（下の監査）。

<picture>
  <source media="(max-width: 640px)" srcset="docs/assets/tween-benchmarks-mobile.png">
  <img src="docs/assets/tween-benchmarks.png" alt="7ライブラリの更新・生成時間を比較した6つの棒グラフ。全数値はリンク先の比較表に掲載。" width="100%">
</picture>

Unity 6000.6.5f1のWindows x64 Mono Release Playerを3回起動して計測しました。2026年12月6日にDevelopmentビルドからReleaseビルドに切り替えて測り直しており、それより前のREADMEの数値はDevelopmentビルドのものです。更新の4項目は描画を含み、TransformにはMeatMotionの座標専用バッチを使いました。更新31項目と生成2項目のすべてで、その項目を測ったライブラリの中でMeatMotionが最短でした（MeatMotionとLitMotionだけを測った項目もあります）。[全項目の比較と起動別のfloat更新時間](docs/pages/benchmark.md)

Unity 6.3の別試験で独立したTransformを16個動かしたところ、手動更新1回はMeatMotionが0.34 µs、LitMotionが0.96 µsでした。数個のUIを動かす用途なら、この差だけで既存のTweenを移行する理由は薄いです。

### 同じAPIで動かしたLitMotionとの比較

両方のライブラリを同じ公開APIと同じsetterで、同じRelease Playerの中で動かす監査も行いました（Mono・IL2CPP・CoreCLR、マシン1台、Unity 6000.7）。UnityのPlayerLoopで動かすと、2項目を除くすべての項目でMeatMotionのフレーム時間が短く、たとえばループするシーケンス32,000本ではLitMotionの0.30〜0.48倍、遅延・ループ・キャンセルのあるColor Tween 64,000個では0.61〜0.80倍でした。遅かったのは、IL2CPPで終わるたびに作り直すVector3 Tween 64,000個（1.07倍）と、CoreCLRで遅延付きでループするVector3 Tween 64,000個（1.03倍）です。MeatMotionは生成後の最初の更新でページを組み立てるので、64,000個ではその更新がLitMotionの1.1〜5.2倍かかります。生成と合わせると多くの項目で短くなりますが、Vector3・ColorのTween 64,000個では1.05〜1.58倍です。値のTweenのマネージドメモリは1.3〜2.0倍です。[方法・全項目・再実行の手順](benchmarks/Audit/README.md)

### 他のライブラリとの比較

| | MeatMotion | LitMotion 2.0.2 | DOTween | PrimeTween |
| --- | --- | --- | --- | --- |
| Burstジョブによる更新 | あり | あり | なし | なし |
| DLLではなくソースを同梱 | あり | あり | なし | あり |
| 1つのハンドルからシーケンスをシーク | 可能 | 可能 | 一部 | 可能 |
| LitMotion 2.0.2のAPI | ほぼ互換（[差の一覧](docs/pages/migration.md)） | — | 不可 | 不可 |
| float 64,000個のフレーム時間中央値 | **1.727 ms** | 2.292 ms | 5.891 ms | 9.260 ms |

MeatMotionはUnity 6.3以降が必要です。LitMotion、DOTween、PrimeTweenはより古いエディタにも対応します。数値はこのリポジトリの比較プロジェクトによるものなので、公開しているハーネスで再現できます。

## LitMotionを使っている場合

`LMotion` を `MMotion` に置き換え、usingとasmdefの参照先をMeatMotionに変更します。画面ごとに切り替えられます。ひとつのシーケンスとその子Tween、ハンドルは同じライブラリにそろえてください。

互換性の基準はLitMotion 2.0.2です。多くのコードは名前空間の変更だけで移行でき、一部の型は名前が変わり、floatの生成は戻り値の型が異なります。Unity 6000.3.29f1で移植した上流テスト149件が通りました。同じフレームに別のTweenをsetterからシークすると挙動が変わります。Prefabなどに保存された旧型名の自動移行も未検証です。[移行手順と既知の差](docs/GUIDE.ja.md#既存プロジェクトの移行)

## ドキュメント

- [クイックスタート](docs/pages/index.md)と[FAQ](docs/pages/faq.md)
- [待機とキャンセル](docs/pages/await.md)、[更新フェーズとクロック](docs/pages/clocks.md)
- [計測の詳細](docs/pages/benchmark.md)
- [APIリファレンス](docs/README.md#api-reference) · [公開ドキュメント](https://meatmotion.garume.work/)

## コントリビュート

IssueとPull Requestを歓迎します。不具合や不足しているバインディングは[Issue](https://github.com/Garume/MeatMotion/issues)で知らせてください。パッチを送る前に[CONTRIBUTING.md](CONTRIBUTING.md)を読んでください。

## ソース構成

| ディレクトリ | 内容 |
| --- | --- |
| [UPMパッケージ](src/MeatMotion/Assets/MeatMotion) | Runtime、Editor、任意の外部連携、パッケージ単体のテスト |
| [Unityプロジェクト](src/MeatMotion) | 実行できるサンプルとシーケンスのプレビュー |
| [比較プロジェクト](benchmarks/TweenComparison) | テスト、比較対象の版、測定手順 |
| [ドキュメント](docs) | Markdown原稿と静的サイトのビルド |

[パッケージ設計](docs/ARCHITECTURE.md) · [実装・APIガイド](docs/GUIDE.ja.md)

## 同じ作者のプロジェクト

- [ContextCircleMenu](https://github.com/Garume/ContextCircleMenu) — Sceneビューで開く円形メニュー。
- [UniAquarium](https://github.com/Garume/UniAquarium) — Unityエディタで水槽を作る。
- [Unity Redux Middleware](https://github.com/Garume/Unity-Redux-Middleware) — AppUI Redux向けのドメインミドルウェア。

## 謝辞

MeatMotionのAPIはannulusgamesの[LitMotion](https://github.com/annulusgames/LitMotion)にならっており、互換性のテストはLitMotion自身のテスト（MIT）を移植したものです。比較プロジェクトは[annulusgames/TweenPerformance](https://github.com/annulusgames/TweenPerformance)をもとにしています。LitMotionの作者とコントリビューターに感謝します。

このブランチの `Runtime/Bulk` は annulusgames の LitMotion から派生しています。
[同梱の著作権表示と MIT ライセンス](src/MeatMotion/Assets/MeatMotion/Runtime/Bulk/LICENSE-LitMotion.md)をご覧ください。

## ライセンス

[MIT](LICENSE)
