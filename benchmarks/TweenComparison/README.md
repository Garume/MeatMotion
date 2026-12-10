# TweenPerformance 共通比較

> **お詫び：MeatMotionはこのベンチマークに向けて調整されています（ベンチマークハック）。以下の数値は実際の使用での性能を示しません。これは私たちの誤りです。MeatMotionは使用しないでください。**

LitMotionのREADMEが指定する [annulusgames/TweenPerformance](https://github.com/annulusgames/TweenPerformance/tree/cf404529ed64a45e34b3fb59bd90ea1b659f0595) から計測ヘルパーとLitMotion・PrimeTween用のアダプターを取り込み、MyMotion・MeatMotion・DOTween・LeanTween・Unity Tweensを追加した。比較対象は7ライブラリ。元コードのライセンスは Upstream-LICENSE.txt に同梱している。

| 実装 | 使用した版 |
| --- | --- |
| MeatMotion | 隣のMeatMotionプロジェクトのパッケージをローカル参照 |
| LitMotion | [025805c](https://github.com/annulusgames/LitMotion/tree/025805c510ea1fcab15c8c257a4eb13339b2ddc9) |
| MyMotion | [8c6222f](https://github.com/seikasan/MyMotion/tree/8c6222fe5cf3c598cce52a25133344f4414d2b57) |
| PrimeTween | 1.5.3 |
| DOTween | [公式リポジトリ bfb02b0](https://github.com/Demigiant/dotween/tree/bfb02b05551a45204352dc43bdc15b882147891a/UnityTests.Unity6000.3/Assets/Plugins/Demigiant/DOTween) の配布物を `Assets/Plugins/Demigiant` に無改変で同梱（[DOTweenライセンス](https://dotween.demigiant.com/license.php)） |
| LeanTween | 2.50.4（OpenUPMの `com.oss.leantween`） |
| Unity Tweens | 3.4.1（OpenUPMの `nl.jeffreylanters.tweens`） |

DOTween・LeanTween・Unity Tweensは、各ライブラリの説明どおりの書き方（DOTweenはgetterとsetter、LeanTweenは更新コールバック、Unity TweensはGameObjectに追加するTweenオブジェクト）で計測する。イージングは他のライブラリと同じく線形にそろえた。LeanTweenとUnity Tweensは時刻を指定して子を挿入するシーケンスを作れないため、シーケンスの行には含めない。

MyMotionがUnity 6.5以上を要求するため、共通比較には6.6.5f1を使う。MeatMotion単体の最低推奨は6.3。計測にはUnity Performance Testing APIを使用する。

## 7ライブラリの生成・更新コスト

64,000個のfloatを更新したとき、描画を含むフレーム時間の中央値はMeatMotionが **1.855 ms**、LitMotion 2.0.2が **2.175 ms** でした。同じ件数のTweenを一括で生成・バインドする時間は、それぞれ6.000 msと12.905 msです。

| 測定項目（ms） | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| floatプロパティ64,000個 | 1.855 | 2.175 | 2.099 | 9.947 | 6.943 | 7.421 | 6.813 |
| Vector3プロパティ64,000個 | 1.709 | 2.119 | 2.018 | 10.427 | 5.843 | 11.068 | 8.647 |
| Transform座標50,000個 | 3.558 | 3.740 | 3.642 | 7.289 | 6.575 | 6.428 | 8.376 |
| 子4個のシーケンス1,024本 | 1.372 | 1.910 | 1.377 | 1.701 | 1.695 | — | — |
| float Tween 64,000個の生成 | 6.000 | 12.905 | 13.869 | 25.463 | 33.276 | 23.311 | 45.523 |
| 座標Tween 50,000個の生成 | 4.617 | 13.821 | 17.386 | 14.478 | 15.857 | 13.142 | 31.131 |

3起動の中央値です。更新は描画を含む600フレーム、生成は容量予約後の1バッチを対象とします。TransformにはMeatMotionの座標専用バッチを使いました。[全項目と再現条件](../../docs/pages/benchmark.md)

## 再実行

このディレクトリで `./run-comparison.ps1 -Standalone` を実行すると、Unity 6000.6.5f1でPlayerをビルドし、結果を `.local/runs/StandaloneWindows64/` に書く。起動ごとの結果を残すには `-Results .local/runs/run-1` のように出力先を変える。Editorで試すときは `-Standalone` を外す。公開しているベンチマークの数値は、Developmentではないビルドで測る `-Standalone -Release` で取った。このときPlayerは `Build/Release/` にビルドされ、結果を自分で出力先に書いて終了する（`Assets/Comparison/ReleasePlayer.cs`）。完了後、指定したディレクトリの `update-summary.csv` で中央値とP95を確認できる。

## 互換性を検証する

Unity 6000.3.29f1で `./run-upstream-tests.ps1` を実行すると、固定したLitMotionのテストを一時プロジェクトで走らせる。
