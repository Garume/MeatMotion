# MeatMotionのパッケージ設計

MeatMotionはUnity 6.3を最低推奨とする独立実装のTweenライブラリとして開発する。
配布単位はUPMパッケージの [com.garume.meat-motion](../src/MeatMotion/Assets/MeatMotion/) とする。
LitMotionをはじめとする他のTweenライブラリは、互換性と速度を検証する比較プロジェクトで参照する。

ソースツリーを開いたときの入口は次の3か所。

| 場所 | 収録内容 |
| --- | --- |
| `src/MeatMotion/Assets/MeatMotion/` | Package Managerで配布するRuntimeとEditor、パッケージ単体のテスト（`Tests/PlayMode` と `Tests/EditMode`。`src/MeatMotion` を開き、Test Runnerで実行） |
| `src/MeatMotion/Assets/Sandbox/`、`docs/` | Unityで動かすサンプルと、日英のドキュメント・APIリファレンス |
| `benchmarks/TweenComparison/` | 他ライブラリと比較するUnityプロジェクト。性能比較のグラフはREADME、再計測と互換性照合の出力はGit管理外の `.local/runs/` |

## RuntimeとEditorの責務

```text
Runtime/
├─ MeatMotion.asmdef
├─ MMotion.cs、MotionHandle.cs、MotionSettings.cs
├─ Builders/       MotionBuilder、FloatMotionBuilder、MotionBuilderExtensions
├─ Core/           MotionWorld、FloatPages、ValuePages、MotionPage、MotionNode、MotionData、MotionTiming、ValueTrack
├─ Scheduling/     MotionScheduler、ManualMotionDispatcher、MotionUpdateDriver
├─ Sequences/      LSequence、MSequence、MotionSequenceBuilder、SequenceItem
├─ Adapters/       IMotionAdapter、BuiltIn/、Strings/、Vibration/
├─ Curves/         イーズ、カーブ評価、floatのBurstカーネル
├─ Collections/    公開するネイティブカーブとプール
├─ Jobs/           MotionUpdateJob
├─ Bindings/       Transform/、Physics/、Audio/、Rendering/、UIToolkit/、UGUI/
├─ Lifecycle/      待機、GameObjectとの寿命連動、ハンドルの一括管理
├─ Diagnostics/    MotionDebuggerと追跡データ
└─ Integrations/   UniTask/、UniRx/、R3/
Editor/
├─ MeatMotion.Editor.asmdef
├─ Scheduling/     EditorMotionScheduler、EditorUpdateDriver
├─ Diagnostics/    MotionDebuggerWindow
└─ Inspectors/     SettingsDrawers
```

Tweenの生成は `MMotion` に集約する。floatには専用ビルダーを使う。シーケンスは `MSequence` と `LSequence` から作成できる。シーケンスは子の配置を担当し、時刻・終端・通知はコアで扱う。アダプターが値を計算し、バインドがその値をUnityのオブジェクトへ書き込む。

フォルダはコードの責務に合わせる。アセンブリは本体・Editor・uGUI/TMP・任意の外部連携の依存関係に合わせる。移設するファイルは既存の `.meta` とともに移動し、UnityのGUIDを維持する。バインド用の公開型は対象名に合わせて `TransformMotionExtensions` などと命名する。

Tweenの更新順や登録・回収を調べる入口は [MotionWorld.cs](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/MotionWorld.cs)。ワールドはスロットの確保と回収、更新順を表すルート配列、`Tick` のループを持ち、条件の合わない区間は1件ずつ進める。ルート256件ごとの区間（[MotionPage](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/MotionPage.cs)）をまとめて進める処理は、floatが [FloatPages.cs](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/FloatPages.cs)、型付きの値が [ValuePages.cs](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/ValuePages.cs) にある。どちらもワールドの配列を直接読む静的クラスで、まとめて進められない区間はワールドの1件ずつの経路に戻す。シーク中の完了・キャンセル通知は [MotionNode.cs](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/MotionNode.cs)、型付きバインドの値の計算は [ValueTrack.cs](../src/MeatMotion/Assets/MeatMotion/Runtime/Core/ValueTrack.cs) が担当する。

Edit Modeでの更新とモード切替を購読するのは [EditorUpdateDriver.cs](../src/MeatMotion/Assets/MeatMotion/Editor/Scheduling/EditorUpdateDriver.cs)。Edit Modeのスケジューラと通常のPlayerLoopは同じRuntime側の更新処理を使う。既存コードの移行手順は [実装・APIガイド](GUIDE.ja.md#既存プロジェクトの移行) にある。

「Reload Domain」を切ったPlay Modeでは、static変数が前のセッションの値を持ち越す。Play Modeの開始時と終了時に、`MotionUpdateDriver.EndSession` がすべてのワールドのTweenをコールバックなしで終わらせ、PlayerLoopの時計と `ManualMotionDispatcher.Default` を戻す。`MotionScheduler.DefaultScheduler`、例外ハンドラー、`MotionDebugger` のフラグは設定として残す。Unity 6.7以降が要求する `NoAutoStaticsCleanup` 属性は、static状態を持つ型ごとに残す理由を添えて付けている。この挙動は `Tests/EditMode/PlayModeTransitionTests.cs` で確認する。

## LitMotionからの段階移行

互換性の目標は、LitMotionの利用者が既存のTweenやシーケンスの組み方を保ったまま移行できることとする。
対象バージョンを固定し、上流テストの結果と実際のLitMotionとの挙動差を記録する。
現在の基準はLitMotion 2.0.2で、setterの中から別のTweenをシークしたときに観測できる時刻など、既知の差も公開する。[互換性の検証](GUIDE.ja.md#互換性の検証)

移行中は両パッケージを共存させる。
たとえば画面の開閉アニメーションなら、子Tweenの生成、親の `LSequence`、画面を閉じるときにキャンセルする `MotionHandle` をまとめて移す。
その画面の名前空間とasmdef参照を切り替えれば、他の画面はLitMotionで動かしたまま検証できる。
旧型に依存するDLLや、シーンとPrefabに保存した型参照は個別に確認する。[移行手順とコード例](GUIDE.ja.md#既存プロジェクトの移行)

## 性能目標と検証方法

目標は、64,000個の別々のfloatプロパティを通常の `MMotion.Create(...).Bind(target, setter)` で更新し、Windows x64の共通比較Playerでフレーム時間の中央値を0.5 ms未満にすること。
LitMotionが紹介するTweenPerformanceを基準に、MeatMotion、LitMotion、MyMotion、PrimeTween、DOTween、LeanTween、Unity Tweensを同じプロジェクトで比較する。
各起動で600フレームを測り、中央値とP95を残す。
floatの最適化では、シーケンスの完了順、setterからのシークやキャンセル、生成と破棄が混ざる場合も既存のテストで確認する。

性能を調べるときは、同じPlayerでTweenなしのフレームとsetterを直接呼ぶフレームも測る。
手動更新のCPU時間はRuntime内の改善を判断するために使い、出荷構成に近いRelease IL2CPPの専用Playerでも通常のPlayerLoopを測る。
結果にはビルド構成、シーン、測定範囲を添える。[比較結果と再実行手順](../benchmarks/TweenComparison/README.md)
