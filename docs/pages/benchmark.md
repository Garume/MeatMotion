# Tweenの生成・更新ベンチマーク

> **お詫び：MeatMotionはこのベンチマークに向けて調整されています（ベンチマークハック）。以下の数値は実際の使用での性能を示しません。これは私たちの誤りです。MeatMotionは使用しないでください。**

この比較では、更新31項目と生成2項目のすべてで、その項目を測ったライブラリの中でMeatMotionの時間が最短でした。条件は、Windowsマシン1台、Mono Release Player、描画込みなのは最初の表の4項目だけ（ほかの項目は更新処理やバッチだけを計時し、MeatMotionとLitMotionだけを測った項目もあります）、生成は容量と対象を用意したあとの1バッチ、TransformはMeatMotion専用の座標バッチです。この用意をせず両方を同じAPIで動かすと、UnityのPlayerLoopで、floatのTweenの生成はどのランタイムでもLitMotionより速く、Vector3・ColorのTweenと、MonoでのTransformのTweenの一部の項目では遅くなります（最大1.6倍）。両方のライブラリを同じ公開APIで動かした LitMotion との監査（MeatMotion が遅い項目を含む）は、このページの最後にあります。

計測にはUnity 6000.6.5f1のWindows x64 Mono Release Player（Developmentではないビルド）を使い、3回起動しました。

**2026年12月6日更新：** 計測をDevelopmentビルドからReleaseビルドに切り替え、このページの全項目を測り直しました。これより前の版の数値は、Windows x64 Mono Development Playerで測ったものです。

## フレーム時間と生成時間

| 測定項目（ms） | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| floatプロパティ64,000個 | 1.727 | 2.292 | 2.100 | 9.260 | 5.891 | 6.255 | 5.779 |
| Vector3プロパティ64,000個 | 1.916 | 2.319 | 1.992 | 10.030 | 5.814 | 7.923 | 7.963 |
| Transform座標50,000個 | 2.738 | 3.010 | 2.928 | 6.646 | 6.636 | 5.722 | 7.470 |
| 子4個のシーケンス1,024本 | 1.239 | 1.557 | 1.516 | 1.449 | 1.649 | - | - |
| float Tween 64,000個の生成 | 4.946 | 11.565 | 12.595 | 23.820 | 27.004 | 14.499 | 28.558 |
| 座標Tween 50,000個の生成 | 3.724 | 10.038 | 12.738 | 12.985 | 13.682 | 8.208 | 26.336 |

シーケンスの行のLeanTweenとUnity Tweensは、時刻を指定して子を挿入するシーケンスを作れないため「-」です。更新は3フレームのウォームアップ後に、描画を含む600フレームを計測しました。生成は容量と対象を用意してから1バッチを計測しました。MeatMotionではTransformに座標専用バッチのLocalPositionTweens.AddWorldPosition、floatの生成に公開APIのMMotionを使いました。

## float更新の起動別フレーム時間

| ライブラリ | 1回目 | 2回目 | 3回目 | 中央値 | P95 |
| --- | ---: | ---: | ---: | ---: | ---: |
| MeatMotion | 1.670 | 1.958 | 1.727 | 1.727 | 3.146 |
| LitMotion | 2.292 | 2.254 | 2.326 | 2.292 | 3.398 |
| MyMotion | 2.150 | 2.089 | 2.100 | 2.100 | 3.141 |
| PrimeTween | 9.260 | 9.728 | 9.190 | 9.260 | 10.548 |
| DOTween | 5.891 | 5.802 | 6.552 | 5.891 | 6.979 |
| LeanTween | 6.846 | 6.171 | 6.255 | 6.255 | 7.327 |
| Unity Tweens | 5.737 | 5.779 | 6.016 | 5.779 | 6.965 |

単位はmsです。中央値とP95はそれぞれ、各起動で計算した値3つの中央値です。

## 追加の比較項目

項目名は比較プロジェクトのテスト名と引数に対応します。GlyphとVector3は描画を含むフレーム時間、その他は手動更新1回または指定した件数の一括処理時間です。8更新をまとめて測った項目は1更新あたりに換算しました。各列は3起動の中央値です。「-」は、そのライブラリに相当する機能が無いか、計測していない組み合わせです。

| 測定項目（ms） | MeatMotion | LitMotion | MyMotion | PrimeTween | DOTween | LeanTween | Unity Tweens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `Churn.ReplaceOnePercent(1)` | 0.249 | 0.662 | 0.730 | - | 894.436 | - | - |
| `Churn.ReplaceOnePercent(997)` | 0.453 | 0.812 | 0.769 | - | 637.444 | - | - |
| `Collection.BoundWeighted64000` | 0.152 | 1.606 | 0.957 | - | 16.131 | - | - |
| `Collection.SampleCurves64000(False)` | 0.197 | 1.727 | 0.394 | - | - | - | - |
| `Collection.SampleCurves64000(True)` | 1.104 | 3.845 | 1.278 | - | - | - | - |
| `ComponentBinding.SpriteAlpha1024` | 0.014 | 0.058 | 0.023 | - | 0.063 | - | - |
| `Debugger.TrackedLifecycle1024(False)` | 0.180 | 1.119 | 0.653 | - | - | - | - |
| `Debugger.TrackedLifecycle1024(True)` | 0.377 | 1.138 | 0.655 | - | - | - | - |
| `Glyph.ChangingText` | 2.085 | 2.328 | 2.098 | - | - | - | - |
| `Glyph.Update` | 1.357 | 2.173 | - | - | - | - | - |
| `Handle.ValueTaskLifecycle1024` | 0.228 | 0.438 | 0.417 | - | - | - | - |
| `Integration.UniTaskLifecycle1024` | 0.234 | 0.429 | 0.371 | - | - | - | - |
| `LoopParityTests.DelayedYoyo64000` | 0.277 | 0.568 | - | - | 15.650 | - | - |
| `RenderPackage.VolumeWeights1024` | 0.0018 | 0.026 | 0.011 | - | 0.057 | - | - |
| `Scheduler.ManualFloat64000` | 0.249 | 0.574 | - | - | - | - | - |
| `String.ChangingText512(False,False)` | 0.019 | 0.089 | 0.093 | - | - | - | - |
| `String.ChangingText512(False,True)` | 0.019 | 0.080 | 0.094 | - | - | - | - |
| `String.ChangingText512(True,False)` | 0.025 | 0.155 | 0.183 | - | - | - | - |
| `String.ChangingText512(True,True)` | 0.024 | 0.137 | 0.170 | - | - | - | - |
| `String.Update1024(0)` | 0.020 | 0.070 | 0.130 | - | - | - | - |
| `String.Update1024(1)` | 0.050 | 0.071 | 0.131 | - | - | - | - |
| `String.Update1024(2)` | 0.021 | 0.109 | 0.160 | - | - | - | - |
| `UIText.SetTMPText256` | 0.043 | 0.096 | 0.095 | - | - | - | - |
| `VectorProperty.Varied` | 1.814 | 2.349 | 2.034 | 10.037 | 6.038 | 8.866 | 8.775 |
| `Vibration.Update4096(0)` | 0.030 | 0.091 | - | - | - | - | - |
| `Vibration.Update4096(1)` | 0.068 | 0.087 | - | - | - | - | - |
| `Vibration.Update4096(2)` | 0.063 | 0.101 | - | - | - | - | - |

Churnの引数は交換する対象の間隔です。Curveの真偽値は重み、Debuggerは追跡情報の読み出し、ChangingText512は順にリッチテキストと日本語の有無を表します。String.Update1024の0・1・2は通常・スクランブル・リッチテキスト、Vibrationの0・1・2はPunch・Random Shake・Perlin Shakeです。

DOTweenは `UpdateType.Manual` と `DOTween.ManualUpdate` で他と同じ手動更新にそろえ、件数・時間刻み・値の検証も同じにしています。毎ループのディレイを持たないため、`DelayedYoyo64000` は先頭に待機を置いた無限ループのシーケンスで書いています。`Churn` は640件の `Kill` と生成を含み、1フレームあたり0.6〜0.9秒かかりました。

MyMotionの固定テキストの文字アニメーションは、アップロードした頂点の誤差が許容値を超えたため集計から除外しました。文字差し替えの試験は頂点検証に合格したため掲載しています。

## 同じAPIで動かしたLitMotionとの監査

上の比較は、各ライブラリの説明どおりの書き方と、MeatMotion専用のTransformバッチを使っています。これとは別に、MeatMotionとLitMotion 2.0.2を同じ公開APIと同じsetterで、同じRelease Playerの中で動かす監査を行いました。Mono・IL2CPP・CoreCLR、マシン1台（Unity 6000.7）で、GCは自動のまま、両方に同じフレームを回し、書き込んだ値をすべて照合しています。

UnityのPlayerLoopで動かすと、2項目を除くすべての項目でMeatMotionのフレーム時間が短く、たとえばループするシーケンス32,000本ではLitMotionの0.30〜0.48倍、遅延・ループ・キャンセルのあるColor Tween 64,000個では0.61〜0.80倍、2〜48個のTweenではすべての項目で短くなりました。次の項目では遅くなりました。

- 終わるたびに作り直すVector3 Tween 64,000個：IL2CPPで1.07倍、手動のディスパッチャーを使うとIL2CPPとCoreCLRで1.00〜1.02倍。終わったTweenの代わりを作る処理がLitMotionより遅く、最悪のフレームは1.54〜1.65倍です。
- CoreCLRでの、遅延付きでループするVector3 Tween 64,000個：1.03倍（手動のディスパッチャーで1,000個のとき1.11倍）。
- MeatMotionは生成後の最初の更新でページを組み立てるので、64,000個の項目ではその更新がLitMotionの1.1〜5.2倍かかります。生成と合わせると多くの項目で短くなりますが、Vector3・ColorのTween 64,000個では1.05〜1.58倍、MonoでのいろいろなTransformのTween では1.15〜1.20倍、ループコールバックやクロージャの付いたTween 256個では2〜6倍です。数個のTweenの項目でも、その処理をプロセスで初めて通る項目では、1回だけ0.1〜0.7 msかかるため、LitMotionの数倍になることがあります。
- 値のTweenはマネージドメモリを、動いている間は1.3〜1.6倍、キャンセルしたあとは1.6〜2.0倍使います。

両方のジョブのワーカーを2本にすると、64,000個の項目はすべてMeatMotionのフレーム時間が短くなりました。いろいろなTransformのTween 256個と、CoreCLRでのUI風のVector3 Tween 256個では1.10〜1.11倍でした。

[方法・全項目・再実行の手順](https://github.com/Garume/MeatMotion/blob/main/benchmarks/Audit/README.md)
