# MeatMotion 実装・APIガイド

[日本語README](../README_JA.md) · [English README](../README.md)

Unity 6.3以降向けの独立したTweenライブラリです。数値・ベクトル・色のTweenをシーケンスに組み合わせたり、独自の値型をアダプターで補間したりできます。

Unity Hubから `src/MeatMotion` を開くとサンプルを試せます。他のプロジェクトに入れるときは、Package Managerの「Install package from git URL」に `https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion` を入力するか、「Install package from disk」で `src/MeatMotion/Assets/MeatMotion/package.json` を選んでください。配布パッケージの依存はBurst・Collections・Mathematicsです。サンプルプロジェクトには比較用のLitMotionも入っています。[最初のCubeを動かすコード](../README.md#move-a-cube)・[静的ドキュメントの起動手順](README.md)

OSS版のRuntime・Editorの配置とアセンブリ境界は[パッケージ設計](ARCHITECTURE.md)にまとめています。

## floatとシーケンス

次の例をMonoBehaviourのStartに置くと、CanvasGroupを1秒でフェードインし、0.5秒待ってからフェードアウトします。既定ではバインド時に開始値を書き込み、その後はUpdateで進みます。状態付きBindはターゲットを引数で受け取るため、ターゲットをキャプチャするラムダを作る必要がありません。

```csharp
var group = GetComponent<UnityEngine.CanvasGroup>();
var sequence = MeatMotion.MSequence.Create()
    .Append(MeatMotion.MMotion.Create(0f, 1f, 1f).Bind(group, (v, g) => g.alpha = v))
    .AppendInterval(0.5f)
    .Append(MeatMotion.MMotion.Create(1f, 0f, 1f).WithImmediateBind(false)
        .Bind(group, (v, g) => g.alpha = v))
    .Run();
```

時間は秒です。`Join` は直前に追加した区間の開始位置に重ねます。`Insert` は絶対時刻に配置し、次の `Append` の位置を保ちます。作成したシーケンスは別のシーケンスの子にできます。親のハンドルで `Time` を設定すると途中へシークし、`Complete()` は終端まで進め、`Cancel()` は現在値で停止します。通常のTweenは完了・キャンセルの時点で `IsActive()` がfalseになり、次の更新でスロットを回収すると `IsValid()` もfalseになります。手動更新では `new MotionWorld()` を作り、ビルダーに `WithScheduler(world)` を指定して `world.Tick(deltaTime)` を呼びます。作成したworldは使用後にDisposeしてください。

Unityの **Tools → MeatMotion → Sequence Preview** で、移動・明るさ・サイズの3つのfloatを結び付けた2.5秒の例を開けます。再生、停止、スライダーでのシークに対応しています。

[プレビューのアニメーション](examples/sequence-preview.gif) は、Unity 6.3.29f1でプレビューを0.025秒刻みでシークして取得した [101時点の値](examples/sequence-preview.csv) から描画しました。

## LitMotionとの互換範囲

### 既存プロジェクトの移行

MeatMotionを追加し、画面や機能ごとに、そのTweenを生成・保持・操作するコードをまとめて移行します。名前空間を次のように変更し、Tweenの生成元を `LMotion` から `MMotion` に変更します。

```diff
-using LitMotion;
-using LitMotion.Extensions;
+using MeatMotion;
+using MeatMotion.Extensions;
```

移行後のシーケンスは次のように書けます。2本目には `WithImmediateBind(false)` を指定し、その開始値の書き込みを再生時まで遅らせています。

```csharp
LSequence.Create()
    .Append(MMotion.Create(0f, 5f, 0.1f).BindToLocalPositionX(transform))
    .AppendInterval(0.05f)
    .Append(MMotion.Create(5f, 2f, 0.1f).WithImmediateBind(false)
        .BindToLocalPositionX(transform))
    .Run();
```

`LSequence.Create().Append(...).Run()` は同じ名前で使えます。完全修飾名やエイリアス、独自アダプターに書いた型名も参照先を替えてください。拡張メソッドの `.BindToPosition(...)` はそのまま使えます。クラス名を直接指定する場合は `LitMotionTransformExtensions.BindToPosition(...)` を `TransformMotionExtensions.BindToPosition(...)` に変更します。

独自のasmdefを使う場合は、本体の参照を `MeatMotion` に、uGUI・TMPを使う場合は加えて `MeatMotion.UI` に設定します。Editor拡張には `MeatMotion.Editor`、UniTask・UniRx・R3連携には使用する `MeatMotion.Integrations.*` を参照します。GUID形式の参照はUnityのInspectorで対象asmdefを選び直せます。

両パッケージを入れて段階的に移行できます。両者は別々にハンドルを管理するため、子Tweenと親シーケンス、ハンドルの保持先、手動更新のDispatcherは同じライブラリにそろえます。LitMotion型を公開するコンパイル済みDLLは、LitMotionへの依存が残ります。

シーン・Prefabに設定を保存している場合は、移行前の値を控え、型の変更後に再読み込みして照合してください。`[SerializeReference]` に保存された旧型名を含むアセットの自動移行は未検証です。依存するコードとアセットを確認した段階でLitMotionを削除します。[Unity 6.3のマネージ参照](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/serializereference)

### 互換性の検証

照合対象はLitMotion 2.0.2のコミット `025805c`。名前空間・型・ハンドルはMeatMotion独自です。既存コードを移行するときは `using LitMotion` などの名前空間とアセンブリ参照を変更してください。

多くのコードは名前空間の変更だけで移行でき、一部の型は名前が変わり、floatの生成は戻り値の型が異なります。Unity 6.3.29f1で上流のテストをMeatMotionに向けて実行し、Play Mode 147件とEdit Mode 2件が通りました。既存アセットの型参照やアセンブリ名は移行時に読み替える必要があります。

| 項目 | 現在の対応 |
| --- | --- |
| 値・Bind | `MeatMotion.MMotion.Create` はfloat・double・int・long・Vector2/3/4・Quaternion・Color・Rectの10型に対応。整数の丸め5種。参照状態0〜3個または構造体1個のBind、即時バインドの切替、完了・キャンセル通知、RunWithoutBinding。組み込みイーズ31種とBind時点で複製するAnimationCurve |
| カーブ・コレクション | `MeatMotion.Collections` のNativeAnimationCurve・UnsafeAnimationCurveはAnimationCurveのキーとWrapModeを取り込み、Burstジョブから評価できる。FastListCore・LinkedPool・ILinkedPoolNodeも使用可能 |
| 独自の値型 | `IMotionAdapter<TValue,TOptions>` で始点・終点・オプションを参照渡しで受け取り、時刻とイーズ適用後の進捗から値を返す。値・オプション・アダプターはいずれもunmanaged |
| Punch・Shake | `MMotion.Punch.Create` と `MMotion.Shake.Create` はfloat・Vector2・Vector3に対応。周波数と減衰、Shakeのモードと乱数シードを指定できる |
| 文字列 | `MMotion.String.Create32Bytes` から `Create4096Bytes` まで5種類のFixedStringに対応。UTF-8のコードポイント単位で切り替え、リッチテキスト、スクランブルの文字種・独自の文字集合・乱数シードを指定できる |
| 遅延・反復 | `WithDelay`（初回のみ／毎回、遅延中の書き込み切替）、`WithLoops`（Restart・Flip・Incremental・Yoyo、負数で無限）、`WithOnLoopComplete`。有限ループはディレイも含めてシーケンスに配置できる |
| 実行 | PlayerLoopの8フェーズ、スケール時間・非スケール時間・実時間（FixedUpdateはスケール時間）、Edit Modeの自動更新、手動更新、独自のIMotionScheduler。シーク・完了・キャンセル、PlaybackSpeedの正・負・0、Preserve後の再シーク、IsPlaying・TryComplete・TryCancel |
| 寿命・待機 | GameObjectの無効化・破棄やMonoBehaviour単体の破棄と連動する `AddTo`、CompositeMotionHandle、ToDisposable、コルーチン、直接のawait、ValueTask、Unity Awaitable。トークンのキャンセル時はTweenへの操作をNone・Cancel・Completeから選択 |
| 設定 | ビルダーの `ToMotionSettings()` と `MMotion.Create(settings)` で値・反復・遅延・イーズ・スケジューラを再利用。SerializableMotionSettingsは組み込みスケジューラをUnityのシリアライズ形式で保存 |
| シーケンス | 各値型のTweenと子シーケンスのAppend・Join・Insert・AppendInterval、親からの前後シーク。`LSequence.Create().Run(builder => ...)` で親のイーズ・ループ・スケジューラ・通知を指定可能。LSequenceは親の完了時に子をCancelしてから親の完了を通知する |
| Transform | `MeatMotion.Extensions` の座標・回転・スケールのバインド38種はシーケンスに参加可能。軸指定は他の軸の現在値を保持する。専用の座標バッチも利用可能 |
| UI | uGUIのText・Graphic・Image・CanvasGroupとRectTransform、UI Toolkitのテキスト・スタイル・進捗バー、TextMeshProのテキスト・色・文字間隔と、文字ごとの移動・回転・拡縮・色の変更。uGUIとUI Toolkitの拡張は対応するUnityパッケージのあるプロジェクトで有効 |
| コンポーネント | Camera、SpriteRenderer、Material、Rigidbody、Rigidbody2D、AudioSource、AudioMixer、IProgress、UnityのILogger。物理の位置・回転はMovePosition/MoveRotationと直接代入を選択できる。物理・音声の拡張は対応するUnityモジュールのあるプロジェクトで有効 |
| デバッグ・Inspector | **Window → MeatMotion Debugger** で追跡を有効にすると、名前・型・スケジューラ・経過時間が表示される。生成時のスタックを記録するとソースを開ける。SerializableMotionSettingsとStringOptionsはInspectorで編集できる |
| 外部ライブラリ | UniTaskの待機・キャンセル・AsyncReactiveProperty、UniRxとR3のObservableとReactiveProperty、R3のDisposableを対応パッケージ導入時に使用可能。ZString導入時は書式付きテキストに使用 |
| レンダリング | SRPのVolume.weightとVisual Effect Graphのfloat・int・Vector2/3/4プロパティをバインド。VFXの名前は登録時にIDへ変換する |
| 低レベルAPI | ManagedMotionDataで状態付きデリゲートを呼び出せる。MotionUpdateJobでは呼び出し側がMotions・Output・完了インデックス用のNativeListを用意し、異なるクロックやループのTweenを並列評価できる |

`await handle` は完了とキャンセルのどちらでも再開します。`await handle.ToValueTask()` と `await handle.ToAwaitable()` は、Tweenをキャンセルすると `OperationCanceledException` を返します。たとえば、画面遷移で待機だけをやめ、Tweenを動かし続ける場合は `await handle.ToValueTask(CancelBehavior.None, cancellationToken)` を使います。

ハンドルの参照・操作とスケジューラの更新はUnityのメインスレッドで行います。各setterは登録順に値を書き込みます。setterから同じフレームに更新される別のハンドルの時刻を読んだり書いたりすると、先に全件の値を評価するLitMotionとは結果が異なる場合があります。たとえば、後続のTweenをシークした場合、MeatMotionはそのフレームの経過時間をシーク後の時刻に加えます。

互換APIの `LSequence` では、子を追加したビルダーを `Run()` の前に破棄すると、LitMotion 2.0.2と同様に子はシーケンスに所有されたままです。追加したシーケンスは `Run()` し、中止するときは親のハンドルをキャンセルしてください。独自APIの `MSequence` は未実行のビルダーを破棄すると子もキャンセルします。

カスタムイーズを `WithEase(curve)` に渡すと、バインド時にキーごとの補間係数を保存します。元のカーブを編集すると、以降のバインドに編集後の値が使われます。同じカーブと再生時刻を共有するTweenは、まとめて進捗を評価します。

ループの差分テストは2種類のディレイと4種類のループに対し、遅延中の書き込みの有無を切り替え、前後のシークと手動更新で値・通知順を照合します。無限ループは `Cancel()` で終了します。

たとえばTextMeshProのラベルに日本語を1文字ずつ表示するには、`using MeatMotion.Extensions;` を追加して次のように書きます。FixedStringのサイズはUTF-8のバイト数で選びます。64バイト型に入る本文は最大61バイトです。

```csharp
MeatMotion.MMotion.String.Create64Bytes("", "読み込み完了🍋", 0.6f)
    .BindToText(label);
```

2文字目だけを上に8単位移動するには、TMPの文字インデックスに1を渡します。文字の回転・拡縮の中心はその文字の四隅の中心です。

```csharp
MeatMotion.MMotion.Create(0f, 8f, 0.3f)
    .BindToTMPCharPositionY(label, charIndex: 1);
```

## 使い方

移動しながら回転するシーケンスは次のように書けます。`MMotion.Create(0, 10, 1)` はint、`MMotion.Create(0f, 10f, 1)` はfloatを補間します。以前の `MMotion.Create(0, 10, 1)` で小数を補間していた箇所には、端点に `f` を付けてください。

```csharp
using MeatMotion;
using MeatMotion.Extensions;
using UnityEngine;

// MonoBehaviourのメソッド内
var move = MMotion.Create(transform.localPosition, Vector3.up * 2, 1).BindToLocalPosition(transform);
var turn = MMotion.Create(transform.localRotation, Quaternion.Euler(0, 90, 0), 1).BindToLocalRotation(transform);
var sequence = MSequence.Create().Append(move).Join(turn).Run();
```

次のコンポーネントをGameObjectに付けると、現在のローカル座標から右に3単位、0.6秒かけて移動します。複数のTransformを同じバッチに登録できます。

```csharp
using MeatMotion;
using UnityEngine;

public sealed class MoveExample : MonoBehaviour
{
    LocalPositionTweens tweens;

    void Start()
    {
        tweens = new LocalPositionTweens();
        tweens.Add(transform, transform.localPosition + Vector3.right * 3f, 0.6f);
    }

    void Update() => tweens.Tick(Time.deltaTime);
    void OnDestroy() => tweens?.Dispose();
}
```

`Add` は開始座標をその場で読み取ります。組み込みイーズ31種を指定でき、既定は `OutQuad` です。時間が0なら即座に移動します。メインスレッドで `Tick` を呼ぶと、Burstで補間と `TransformHandle.localPosition` への書き込みをまとめて実行します。終了したTweenと、対象が破棄されたTweenは次の更新で取り除きます。

## ベンチマークの再実行

実際のゲームで通常のUpdateに割り当てたTweenのコストを調べるには、Unity ProfilerのCPU Usageで `MeatMotion.Update` を選びます。登録したsetterの実行時間も含みます。FixedUpdateや手動更新は別のタイミングで実行します。[共通ベンチでの測定例](../benchmarks/TweenComparison/README.md)

WindowsのPowerShellで、`src/MeatMotion` から次の2行を実行します。Unityの場所は環境に合わせて書き換えてください。

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath . -buildTarget Win64 -executeMethod BenchmarkBuild.Build | Out-Null
.\Build\MeatBench.exe -batchmode -nographics -meatResults Results | Out-Null
```

1行目はWindows x64の非Development Mono Playerを `Build/MeatBench.exe` にビルドし、2行目はそれを描画なしで起動して `Results` に結果を書きます。初回ビルド時はパッケージ取得にネットワーク接続が必要です。

比較対象は元資料と同じLitMotion `025805c` の `ManualMotionDispatcher.Update` と `BindToLocalPosition` です。独立したルートと共通親の直下で、両ライブラリが同じTransform群を更新します。各Tweenは原点から (8, −4, 2) までをOutQuadで移動し、所要時間は20〜26秒です。各実装を20回ウォームアップした後、60更新を1試行として9回測り、先に測る実装を交互に入れ替えます。各試行の直後に全Transformの座標を期待値と照合します。

`Results/samples.csv` は全試行の平均更新時間とメインスレッドのマネージド割り当てバイト数、`Results/summary.csv` は各条件の中央値です。計測区間は手動更新の呼び出しに限ります。生成、完了、描画、物理、フレーム後段の階層更新、Unityのフレームスケジューリングは含みません。破棄済みターゲット、補間途中、終了時の座標と登録解除、時間0はPlayer内で別途検証します。

## 2026-12-02の実測

Unity 6000.3.29f1、Windows 11、Ryzen AI 9 HX 370、Mono x64、Burst 1.8.28。Playerを3回起動しました。表は各起動で得た9試行の中央値を取り、さらに3起動の中央値を取った値です。単位は1更新あたりのマイクロ秒です。

| 階層 | Tween数 | MeatMotion | LitMotion |
| --- | ---: | ---: | ---: |
| 独立ルート | 16 | 0.34 | 0.96 |
| 独立ルート | 1,024 | 21.13 | 70.06 |
| 独立ルート | 16,384 | 416.33 | 480.81 |
| 共通親の直下 | 16 | 0.51 | 1.33 |
| 共通親の直下 | 1,024 | 21.02 | 55.65 |
| 共通親の直下 | 16,384 | 421.49 | 378.43 |

1,024個では、どの起動でもMeatMotionの更新時間が短くなりました。16,384個の独立ルートでは起動によって順位が逆転しました。初回はMeatMotionが1,171 µs、LitMotionが744 µsで、2〜3回目はそれぞれ406〜416 µsと459〜481 µsでした。共通親で16,384個の条件では3回ともLitMotionが速く、初回の値は両実装とも大きくなりました。原因の切り分けは未実施です。

全324試行で、計測区間のメインスレッドのマネージド割り当ては0 Bでした。各起動の全座標照合とライフサイクル検証も通過しました。次の比較候補は同じシーンでの IJobParallelForTransform と、実フレームあたり1回更新した場合の時間です。

## 実フレームでの更新とTransform Job

6.3.29f1の非Development Windows x64 Mono Playerを描画なしで起動し、MonoBehaviour.Updateから1フレームに1回だけ更新した。Tweenに渡す時間は1/60秒に揃えた。30フレームのウォームアップ後に120フレーム測り、3巡で各方式の実行順を入れ替えた。表は各巡の中央値をさらに3巡で集約したもの。単位は更新呼び出し1回あたりのµs。JobにはスケジュールからCompleteまでの待ち時間を含む。

| 階層 | 件数 | MeatMotion | LitMotion | Transform Job試作 |
| --- | ---: | ---: | ---: | ---: |
| 独立ルート | 16 | 0.5 | 1.0 | 1.6 |
| 独立ルート | 1,024 | 20.9 | 56.9 | 27.0 |
| 独立ルート | 16,384 | 406.4 | 521.3 | 298.9 |
| 共通親 | 16 | 0.5 | 1.0 | 1.5 |
| 共通親 | 1,024 | 21.5 | 55.3 | 8.4 |
| 共通親 | 16,384 | 401.6 | 368.9 | 129.8 |

1,024個の独立ルートではフレーム全体の間隔もMeatMotion 26.7 µs、LitMotion 65.8 µsだった。共通親ではそれぞれ26.8 µsと64.9 µs。全54ケースで終了時の全対象座標が一致した。実験用Jobは登録済みの生存ターゲットを固定し、補間と書き込みだけを行う。本体の完了・破棄・重複登録の処理は含まない。この結果だけでは本体に組み込む切替件数は決められない。

Playerでの再測定は、上でビルドしたPlayerを `-batchmode -nographics -meatFrames Results\frames.csv` で起動する（`Results` フォルダは先に作っておく）。各フレームの更新時間と、更新開始から次フレームの更新開始までの間隔が Results/frames.csv に出る。Editorでは `Assets/Sandbox` のBenchmarkシーンを開き、Edit Modeで Tools → MeatMotion → Run frame benchmark を選ぶと Results/frames-editor.csv に同じ列が出る。

Unity 6.3.29f1のEditorでも全6,480サンプルを取得した。1,024件の独立ルートの更新呼び出しは、3巡の中央値でMeatMotion 120.2 µs、LitMotion 173.5 µs、Transform Job 81.0 µs。共通親では順に57.8、97.1、32.3 µsだった。

## 複数ライブラリでの共通比較

ワールド座標は `AddWorldPosition(target, destination, seconds, ease)` で登録できる。50,000件のワールド座標と64,000件のfloatプロパティを扱う上流ベンチを別プロジェクトに収録した。MyMotionとPrimeTweenを含む計測結果、パッケージの版、再現手順は [TweenComparison](../benchmarks/TweenComparison/README.md) にある。
