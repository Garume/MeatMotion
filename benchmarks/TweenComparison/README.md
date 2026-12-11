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

64,000個のfloatを更新したとき、描画を含むフレーム時間の中央値はMeatMotion 0.2.0が **1.727 ms**、LitMotion 2.0.2が **2.292 ms** でした。同じ件数のTweenを一括で生成・バインドする時間は、それぞれ4.946 msと11.565 msです（2026年12月6日、Release Player。この表の以前の版はDevelopment Playerの値でした）。

| 測定項目（ms） | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| floatプロパティ64,000個 | 1.727 | 2.292 | 2.100 | 9.260 | 5.891 | 6.255 | 5.779 |
| Vector3プロパティ64,000個 | 1.916 | 2.319 | 1.992 | 10.030 | 5.814 | 7.923 | 7.963 |
| Transform座標50,000個 | 2.738 | 3.010 | 2.928 | 6.646 | 6.636 | 5.722 | 7.470 |
| 子4個のシーケンス1,024本 | 1.239 | 1.557 | 1.516 | 1.449 | 1.649 | — | — |
| float Tween 64,000個の生成 | 4.946 | 11.565 | 12.595 | 23.820 | 27.004 | 14.499 | 28.558 |
| 座標Tween 50,000個の生成 | 3.724 | 10.038 | 12.738 | 12.985 | 13.682 | 8.208 | 26.336 |

Windowsマシン1台、Unity 6000.6.5f1のMono Release Playerを3回起動した中央値です。更新は描画を含む600フレーム、生成は容量と対象を用意したあとの1バッチを対象とします。TransformにはMeatMotionの座標専用バッチ（`LocalPositionTweens.AddWorldPosition`）を使い、ほかのライブラリは通常のAPIです。両ライブラリを同じ公開APIで動かしたLitMotionとの監査は [../Audit/README.md](../Audit/README.md) にあります。[全項目と再現条件](../../docs/pages/benchmark.md)

## 再実行

このディレクトリで `./run-comparison.ps1 -Standalone` を実行すると、Unity 6000.6.5f1でPlayerをビルドし、結果を `.local/runs/StandaloneWindows64/` に書く。起動ごとの結果を残すには `-Results .local/runs/run-1` のように出力先を変える。Editorで試すときは `-Standalone` を外す。公開しているベンチマークの数値は、Developmentではないビルドで測る `-Standalone -Release` で取った。このときPlayerは `Build/Release/` にビルドされ、結果を自分で出力先に書いて終了する（`Assets/Comparison/ReleasePlayer.cs`）。完了後、指定したディレクトリの `update-summary.csv` で中央値とP95を確認できる。

## 互換性を検証する

Unity 6000.3.29f1で `./run-upstream-tests.ps1` を実行すると、固定したLitMotionのテストを一時プロジェクトで走らせる。
