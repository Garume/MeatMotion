# MeatMotion.Bulk と LitMotion の比較手順

標準の比較では、どの件数でも `MeatMotion.Bulk.LMotion` を呼び出します。
既存の `MeatMotion.MMotion` を使った測定は別に扱います。
実装の使い方は[パッケージのガイド](../../src/MeatMotion/Assets/MeatMotion/BULK.md)にあります。

## Windows で再現する

Windows x64 で、Unity 6000.7.0b11 と Windows 用のビルドモジュール、Git for Windows、Python 3.10 以降を使います。
リポジトリのルートから PowerShell で実行します。
次の例の `$editor` は手元のインストール先に合わせます。

```powershell
$editor = 'C:\Unity\6000.7.0b11\Editor\Unity.exe'
Set-Location benchmarks\Audit
.\build.ps1 -Editor $editor -Backends IL2CPP,CoreCLR -Suffix '-bulk'
py -B test_run_bulk.py
py -B run_bulk.py results-main --tag bulk --mode mix --rows run,t3,t1,churn --counts 1000,4096,50000
py -B run_bulk.py results-main --verify
```

ビルドには同じテストシーンと両方のライブラリを含めます。
LitMotion は [61a1992](https://github.com/annulusgames/LitMotion/tree/61a199226bffc2aa9645c9d6b266028381b0ac95) に固定しています。
`run_bulk.py` は、ビルドに記録されたソース、設定、実行ファイルのハッシュを照合し、実験用の定義があるビルドを拒否します。
ビルド記録にはアセンブリ定義、パッケージのロックファイル、Burst のバージョンとプロジェクト内の設定ファイルの有無も残します。
別に取得した LitMotion の Git リポジトリがある場合、次のコマンドでコミットの内容と Unity が実際に使う Runtime の全ファイルを照合できます。
テキストの改行コードだけをそろえ、ファイルの過不足も調べます。C# は Windows のキャッシュのバイト列も照合します。

```powershell
py -B verify_reference.py C:\work\LitMotion
```

単体版を作る際に、最適化したランタイム、アセンブリ定義、ジェネレーターと Unity のインポート設定が計測時と一致するかを調べられます。

```powershell
py -B ../../tools/pack_bulk.py dist --stamp Build-IL2CPP-bulk/sources.txt --stamp Build-CoreCLR-bulk/sources.txt
```

計測用プレイヤーには従来の MMotion も含まれます。Bulk と LitMotion の両方で MMotion の起動時の準備が終わるのを待ちます。
単体版を使った比較では従来の MMotion を読み込みません。ゲームの起動時間全体は測定しません。

測定前に、標準の比較で用いる ForkLib と LitLib の API 呼び出しを行ごとに照合します。
名前空間のインポート、クラス名、結果のラベルをそろえ、空行とコメント行を除いて違いがあれば停止します。
各測定の出力先には、空白を含まない新しいディレクトリ名を指定します。
ビルドを別プロジェクトに置いた場合は `--project` でその Audit プロジェクトを指定できます。

標準の6シードで上のコマンドを実行すると、2バックエンド × 4行 × 3件数 × 6シード × 2ライブラリの288起動になります。
最初に短時間で動作を確認するには、例えば `py -B run_bulk.py smoke --tag bulk --mode mix --rows run --counts 1000 --seeds 117` を使います。
同じ端末で同時に複数の測定を走らせると、CPU の競合が結果に影響します。

## 単体版だけを入れたプレイヤーを作る

従来の MMotion の初期化がない状態でも、同じ入力で両ライブラリを比べられます。
`benchmarks/Audit` から次の例を実行します。`$editor` は上と同じです。出力先には新しい短いパスを使います。

```powershell
$workspace = 'C:\Temp\bulk-player'
$project = Join-Path $workspace 'benchmarks\Audit'
$package = py -B ../../tools/pack_bulk.py dist-standalone | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'Package build failed' }
py -B stage_standalone.py $workspace $package.path
if ($LASTEXITCODE -ne 0) { throw 'Staging failed' }
& "$project\build.ps1" -Editor $editor -Backends IL2CPP,CoreCLR -Suffix '-solo'
py -B stage_standalone.py $workspace $package.path --verify
if ($LASTEXITCODE -ne 0) { throw 'Unexpected staged file' }
py -B ../../tools/pack_bulk.py $package.path --verify --stamp "$project\Build-IL2CPP-solo\sources.txt" --stamp "$project\Build-CoreCLR-solo\sources.txt"
if ($LASTEXITCODE -ne 0) { throw 'Package and player differ' }
py -B check_bulk.py solo-check --project $project --tag solo --player-loop --seeds 117,2341
if ($LASTEXITCODE -ne 0) { throw 'Agreement check failed' }
py -B run_bulk.py solo-fixed --project $project --tag solo --mode mix --rows run,t3,t1,churn,two --counts 1000 --settle fixed
py -B run_bulk.py solo-fixed --verify
```

既に作成済みのアーカイブを検査する場合、`$package` を読み込む行で `py -B ../../tools/pack_bulk.py <アーカイブのパス> --verify` の出力を `ConvertFrom-Json` に渡します。
[準備スクリプト](stage_standalone.py) はチェックアウトしたファイルとアーカイブの全内容を照合します。一致したファイルを Unity のローカルパッケージとして配置し、テストプロジェクトの依存先を切り替えます。
`MeatLib.cs` を外し、計測コードから従来のライブラリを選ぶ処理と初期化の参照だけを取り除きます。計測区間と出力の照合手順は変わりません。
両ライブラリの全起動で `#warmup,nothread,wait_frames=0` になることを確認します。このプレイヤーでは従来の MMotion の比較は行えません。
計測前の追加更新や16 ms の休止を試す場合は、後述の `--settle` を変えて新しい出力先で実行します。

## ソースジェネレーターを使った場合

`--binding generated` を付けると、Bulk 側は [GeneratedLib.cs](Assets/Audit/GeneratedLib.cs) で宣言した `Play` を使います。
LitMotion 側の呼び出しは通常の比較と同じです。
この比較は書き込み先を指定する API が異なります。通常の `Bind` 同士の集計とは分けてください。

```powershell
py -B check_bulk.py check-generated --tag bulk --binding generated --seeds 117
py -B run_bulk.py results-generated --tag bulk --binding generated --mode mix --rows run,t3,t1,churn --counts 1000,4096,50000
py -B run_bulk.py results-generated-ui --tag bulk --binding generated --mode ui --rows ui-fade,ui-move,ui-pulse,ui-screen,ui-move-scale --counts 4,64,256,1000
py -B report_bulk.py report-generated results-generated results-generated-ui
```

`mix`、`pairs`、`alloc` では、上の4行、型の番号で構成した行、表の `ease3` から `hybrid` までを選べます。
`ui` は全5行、`mem` は `uniform`、`ui-mixed`、`v3-ui`、`t1`、`t3`、`run` に対応します。
`info` と `scale` では数値や Transform を扱う行も使えます。
`ui-fade` は完了通知、`ui-move` はハンドルの `await` を含みます。
`ui-move-scale` は同じ RectTransform でワールド座標とローカルスケールを同時に動かします。どちらも `Vector3` で、2種類の書き込み先が交互に並びます。件数は項目数で、1項目当たり2本の Tween が動きます。
状態を複数渡す行やカスタムカーブなど、専用の呼び出しを用意していない行を選ぶと停止します。

ビルドにはジェネレーターの DLL と Unity のインポート設定のハッシュも記録します。
生成 API の測定では起動時に選んだ実装を `#binding` に記録します。
`--verify` は起動記録と実際の実装が対応しているか調べ、`report_bulk.py` は2種類の API が混在する入力を拒否します。

## 件数や型が変わると何が変わるか

この比較で使う実装は、全件数で同じです。`run_bulk.py` の `--rows`、`--counts`、`--seeds` は測定用の入力を選びます。
ライブラリは各フレームで、同じタイミングで更新するグループごとに補間をどこで計算するかを決めます。
値の型、オプション、アダプターの組み合わせが違えば、別のグループになります。

### 数値計算を行う場所

[UpdateRunner.cs](../../src/MeatMotion/Assets/MeatMotion/Runtime/Bulk/Internal/UpdateRunner.cs) の判断に使う数値を示します。
通常の補間は1件を1、`Quaternion` の補間は1件を1.5として数えます。
`AnimationCurve` を指定した Tween には1件ごとに2.5を足します。以下の上限は、この重みを掛けた後の値です。
ワーカー数が1以上のときの目安は次のとおりです。

| 条件 | メインスレッドで計算する上限 |
| --- | --- |
| 通常のグループ | `min(3072, 1024 + 128 × ワーカー数)` |
| 256を超えるグループが2つ以上あり、全体が `min(3072, 1536 + 128 × ワーカー数)` を超えるとき | 1グループにつき256 |

計算量が上限を超えると、ワーカーに処理を分けます。全体が1,024以下のときはワーカー数の問い合わせを省けます。
たとえばカスタムカーブを使わない `float` が1,025件なら、ワーカーが1つでも通常の上限に収まります。
16件以下のグループはアダプターにかかわらず同期実行します。組み込みの数値アダプター以外は、16件を超えると並列ジョブを使います。

比較対象の [LitMotion の UpdateRunner](https://github.com/annulusgames/LitMotion/blob/61a199226bffc2aa9645c9d6b266028381b0ac95/src/LitMotion/Assets/LitMotion/Runtime/Internal/UpdateRunner.cs) は、
カスタムカーブを使わない `float` と `Vector4` では1,024件まで同期実行し、他の型では16件を超えるとジョブを使います。
したがって、6型で合計1,000件では4型のジョブ起動を省けることが多く、`float` だけの1,000件では両方とも同期実行します。
両条件を分けて読みます。起動と完了待ちを含むため、ここで測った比は補間の算術演算だけの比とは異なります。

### 補間順と書き込み

- 数値をメインスレッドで補間するときは、時刻、値、書き込みフラグを配列順に読み書きします。イージングによる並べ替えは行いません。
- 同じフレームの出力をそろえてから、元の格納順に値を渡します。1状態の `Bind` で全件のデリゲートが同じオブジェクトなら、その参照をまとめて読みます。生成した `Play` では全件が同じ書き込み先の宣言なら、その処理をまとめて呼び出せます。どちらも対象ごとに値を渡します。
- カスタムカーブは登録時にキーを複製します。同じ区間の中では補間の係数を再利用します。シークやループで区間を出ると再びキーを探します。
- 完了通知などの列は、使い始めた時点でその型のストレージに確保します。1件の通知登録で全件分の列を持つ場合があるので、通知のない行と `events` を別に確認します。

数値は開発用の入力で選んだ設定です。プロセッサ、ワーカー数、他のジョブの負荷で有利な範囲は変わります。
ワーカー数を指定した比較では、Unity が報告した数を各 CSV の `#workers` と照合します。
メモリ専用の `mem` は既定のワーカー設定で起動し、この項目は記録しません。

## 各行の意味

| `--rows` | 入力 |
| --- | --- |
| `run` | float、Vector2、Vector3、Vector4、Color、Quaternion の6型から均等な確率で抽選 |
| `t3` | float、Vector3、Color の3型から抽選 |
| `t1` | float のみ |
| `churn` | 6型の混合で、終了した Tween の枠に別の Tween を作成 |
| `s2` と `s3` | float のバインドにそれぞれ2つ、3つの状態を渡す |
| `curve` | float に、重み付きのキーを含む AnimationCurve を指定 |
| `partial` | float の各 Tween に1/8の確率で AnimationCurve を指定し、残りには標準のイージングを使う |
| `ease3` | float で Linear、InOutQuad、OutCubic の3種類に絞る |
| `loops` | 6型すべてを0.5〜3秒の無限ループにして2周目以降を測る |
| `events` | float の100件ごとの先頭に完了通知を登録。定常時間の計測後に作り直し、後半の割り当て計測までに通知回数を検証 |
| `two` | 同じ float の書き込み先を2種類に分けて交互に作成 |
| `hybrid` | 生成 API の比較専用。`two` と同じ入力で、片方の書き込み先にだけ Bind を使う。LitMotion は両方とも Bind |
| 数字の列 | `0` から `5` が順に6型を表す。`00024` なら float が60%、Vector3 と Color が各20%の確率で選ばれる |

`run`、`t3`、`t1` では31種類のイージング、4種類のループ、開始値、終了値、遅延、再生時間を入力ごとに変えます。
半数を目安に、0.5〜3秒の無限ループと20〜24秒の単発を選びます。
単発も定常更新の計測が終わるまで動きます。
終了処理を含む時間は `churn` で測ります。
この行では0.5〜3秒で1〜3回繰り返し、同じ枠の前の Tween が終了したことを確認して次を作成します。
型、入力値、設定を選ぶ処理と、次に使える枠を探す処理は計測から外し、ライブラリに渡す呼び出しを計測します。

行の実装は [AuditProbe.cs](Assets/Audit/AuditProbe.cs) にあります。
両者を呼び出すコードは [ForkLib.cs](Assets/Audit/ForkLib.cs) と [LitLib.cs](Assets/Audit/LitLib.cs) で確認できます。
ベンチマークの環境変数を読むのは測定側です。

## PlayerLoop の時間

`--mode mix` は1回の起動で1ライブラリの1条件を測ります。
同じ入力の2起動を隣り合わせにし、シードごとに先に起動するライブラリを交代します。
各シード内では条件の順番をシャッフルします。シードを偶数個指定すると、条件ごとにどちらも同じ回数だけ先に起動します。
同じシードで `--fork-first` を追加すると、各ペアの起動順だけが逆になります。
ライブラリの Update の前後に時刻を記録し、必要な場合はそのフレームの再生成などの呼び出し時間を加えます。
描画を無効にした Release プレイヤーで、シミュレーションは1フレームにつき1/60秒進めます。
ライブラリの処理時間からゲーム全体の FPS は求められません。

| 指標 | 計測時点 |
| --- | --- |
| `cold_create_first_us` | このプロセスで最初の作成と初回更新。コードの初期化コストを含む |
| `frame_med_us` | 作り直した後の60〜299フレーム目の中央値。先頭を0と数える |
| `steady_frame_med_us` | 再生が330フレーム進んだ後の240フレームの中央値 |
| `steady_frame_p95_us` | 同じ240フレームを昇順に並べ、先頭から228番目の値 |
| `steady_wall_med_us` と `steady_wall_p95_us` | 同じ240フレームで、プレイヤー全体の1フレームの所要時間を集計 |
| `steady_process_cycles` | その240フレームの全スレッドの CPU サイクルの合計。どちらの全体指標も Unity や測定コードの処理を含む |
| `create_first_steady_us` | 定常更新の計測後に作り直した1回分の作成と初回更新 |
| `create_first_repeat_med_us` | さらに作り直して各回の作成時間と初回更新時間を足し、合計の中央値を計算。既定は15回 |

既定の `--settle fixed` では、300回更新した後、最初の作成から2秒に達するまでメインスレッドを休止させます。
待っている間に PlayerLoop の追加更新はありません。CoreCLR がバックグラウンドでコンパイルする時間を確保するためです。
その後30回更新してから定常時間を測ります。実際の更新回数 `steady_ticks_before` が330でなければ検証は失敗します。
段階的なコンパイルがすべて済んだという保証はないため、最初の300フレームの時間も残します。

`--settle continuous` では、同じ330回の更新を待機なしで進めます。
`--settle paced` では、`fixed` の2秒待機の後、準備の30回と定常の240回の各フレームの直前にメインスレッドを16 ms 休止させます。
ライブラリの更新時間には休止を含めず、`steady_wall_med_us` には含めます。再生時間の刻みは同じです。
この対照は、間隔を空けると相対的な速さが変わるかを見ます。描画やゲームの処理を含む実際の60 fps 動作は再現しません。
`--settle legacy` では、旧手順を再現するため `timeScale` を0にして2秒に達するまで更新を繰り返します。
この旧手順だけは、シミュレーションが止まっている間も実装ごとに異なる回数の更新が入り得ます。
回数は `steady_paused_frames` に記録します。手順ごとに集計を分けてください。

### 実際の更新回数を増やす

`--mode mix` で `--settle warmed` を選ぶと、起動直後の作成と初回更新を測った後、
同じ入力で512回更新して取り消す処理を8回繰り返します。合計4,096回の更新と、取り消し後の8回の整理があります。
有限の Tween がすべて終了した状態で更新し続けるのを避けるため、同じ表を使って毎回作り直します。
`churn` では終了した枠に次の Tween を作る処理も続けます。

32回ごとに10 ms 休止し、全体で1秒を超えるようにします。各回の再生時間は通常と同じ1/60秒です。
実測した更新回数、整理の回数、再生時間、実時間を `warm_ticks`、`warm_cleanup_ticks`、
`warm_simulated_s`、`warm_wall_us` に記録します。最後の512回が終わった時点でも全要素の値を保存して照合します。
準備中も両ライブラリに本計測と同じ計時処理を通し、4,096回分の処理時間の合計を `warm_work_us` に記録します。
時間を変換する処理などが定常更新の途中で初めて最適化される影響を抑えるためです。追加の準備をしない手順にはこの値はありません。
その後に作り直し、`fixed` と同じ330回の更新と240回の計測を行います。
最初の作成から2秒という下限には、この追加処理の時間も含まれます。
`--settle warmed-paced` の場合は、作り直した後に `paced` と同じ間隔を空けます。
いずれも、最初の作成と初回更新を除く計測値には、追加処理中のコンパイルやバッファー拡張が影響し得ます。

### CoreCLR のコンパイルを確認する

新しい計測用プレイヤーの `mix` では、定常更新の240回と、追加の作成と初回更新の繰り返し全体について、
処理時間と CPU サイクルの計測区間の外でプロセス全体の JIT カウンターを読みます。
[GetCompiledMethodCount(false)](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.jitinfo.getcompiledmethodcount?view=net-10.0)
でコンパイル数、[GetCompilationTime(false)](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.jitinfo.getcompilationtime?view=net-10.0)
で合計時間を取得します。CoreCLR でカウンターが使えない場合は検証に失敗します。IL2CPP と Mono では各値に `-1` を記録します。

`steady_jit_n` と `steady_jit_us` は定常時の増分、`repeat_jit_n` と `repeat_jit_us` は繰り返し時の増分です。
計測の前後の値も `start_n`、`end_n`、`start_100ns`、`end_100ns` で終わる列に残し、差を検算します。
増分には測定コードや他のスレッドでの処理も入ります。個々のメソッドの最適化段階は判定できません。
増分が0のときも、すべてのメソッドが最終段階までコンパイルされたとは限りません。増分にかかわらず全件を集計します。

### 比の読み方

同じ入力の各回で Bulk の所要時間を LitMotion の所要時間で割り、その比の中央値を `summary.csv` の `ratio` に記録します。
1未満なら Bulk の方が短いことを示します。
`lit` と `fork` はそれぞれの絶対時間の中央値なので、両列を割った値は `ratio` と異なることがあります。
単位が `_us` ならマイクロ秒です。
ゼロ除算になる場合などは比を空欄にして、絶対値を残します。

CoreCLR では、`CreateConfigured`、`CreateProperty`、`WriteBlock` に `MethodImplOptions.AggressiveOptimization` を指定しています。
既定の設定で作成する `CreateDefault` を呼び出し元に展開するかどうかは、CoreCLR の JIT に任せます。
初回から最適化したコードを使うため、JIT コンパイルに時間がかかる場合があります。
初回の `cold_create_first_us` と、定常後の `create_first_steady_us`、繰り返したときの `create_first_repeat_med_us` をそれぞれ確認してください。
この属性は IL2CPP と Mono 用のビルドには入りません。

## 条件を変える

```powershell
py -B run_bulk.py states --tag bulk --mode mix --rows s2,s3,curve,partial --counts 500,1000,2000
py -B run_bulk.py variations --tag bulk --mode mix --rows ease3,loops,events,two --counts 1000,4096
py -B run_bulk.py generated-variations --tag bulk --mode mix --binding generated --rows ease3,loops,events,two,hybrid --counts 1000,4096
py -B run_bulk.py reversed --tag bulk --mode mix --rows run,t1 --counts 1000 --fork-first
py -B run_bulk.py continuous --tag bulk --mode mix --rows run,t1 --counts 1000 --settle continuous
py -B run_bulk.py paced --tag bulk --mode mix --rows run,t1 --counts 1000 --settle paced
py -B run_bulk.py legacy --tag bulk --mode mix --rows run,t1 --counts 1000 --settle legacy
py -B run_bulk.py warmed --tag bulk --mode mix --rows run,t3,t1,churn,two --counts 1000,4096,50000 --settle warmed
py -B run_bulk.py warmed-paced --tag bulk --mode mix --rows run,t3,t1,churn,two --counts 1000,4096,50000 --settle warmed-paced
py -B run_bulk.py workers --tag bulk --mode mix --rows run,t1 --counts 1000,4096 --workers 2,4
py -B run_bulk.py edges --tag bulk --mode pairs --rows run,t3,t1,churn,0000012345,222234,455 --counts 19,73,257,491,743,997,1000,1031,1477,1951,2053,4096,9833,50000 --repeats 10 --frames 128
py -B run_bulk.py components --tag bulk --mode ui --rows ui-fade,ui-move,ui-pulse,ui-screen --counts 16,256
py -B run_bulk.py objects --tag bulk --mode info --rows transform-roots,transform-shared,delay-loop-cancel,interactive --counts 256,4096
py -B run_bulk.py events --tag bulk --mode validation --rows natural-oncomplete,natural-await,natural-asyncawait,ui-loopcallback --counts 256,4096
py -B run_bulk.py many --tag bulk --mode scale --rows transform-mixed --counts 4096
py -B run_bulk.py gc --tag bulk --mode alloc --rows run,churn,curve --counts 1000
py -B run_bulk.py gc-long --tag bulk --backends IL2CPP --mode alloc --rows run,t1,churn --counts 1000 --alloc-frames 16384
py -B run_bulk.py memory --tag bulk --mode mem --rows v3-ui,ui-mixed,uniform --counts 64000,128000
py -B run_bulk.py memory-mix --tag bulk --mode mem --rows run,t3,t1,s2,s3,curve,partial --counts 64000,128000
```

`pairs` は同じプロセス内で双方を手動更新する診断用の測定です。
同じ入力を各2回予熱してから、計測順を交互に変えて比較します。
シードごとに繰り返しの比の中央値を求め、その後でシード間の中央値を計算します。
PlayerLoop とはジョブの待ち時間が異なるため、結果は別に集計します。
`churn` の手動比較だけは、再生成に使う型を両者とも時刻ゼロで一度登録し、リセットしてから測ります。
途中で新しい型を登録したときの時計の扱いが異なるためです。
その差は [AuditPairs.cs](Assets/Audit/AuditPairs.cs) で別に確認し、`#late_registration` に保存します。

`ui`、`info`、`validation`、`scale` と `mem` のうち `v3-ui`、`ui-mixed`、`uniform` は同じシナリオを繰り返します。
これらの条件では、シード数が独立起動の反復数に当たります。
`mem` で `run`、`t3`、`t1`、`s2`、`s3`、`curve`、`partial` を指定した場合は、シードに応じて入力が変わります。
`ui-screen` の件数は項目数で、各項目には3本の Tween があり、動いていないフレームも含みます。
`alloc` は割り当てを確認するための独立した起動です。
CoreCLR では割り当て総量を、IL2CPP では手動 GC に切り替えた上でヒープ使用量を読みます。
初期は60〜299フレーム目、後半は作り直して1,800フレーム進めた後の240フレームを確認します。
`--alloc-frames` で後半だけ延ばせます。繰り返し発生する小さな割り当ては、計測を長くすると見つけやすくなります。
IL2CPP の 0 B は、測定の分解能内で増加がなかったという意味です。
後半には単発の Tween が終了しています。最後に有効だった件数が `late_active` です。
`churn` では終了した枠の再利用も続けます。

割り当ての指標は、起動時の `#runtime` と照合します。
`total` は [GC.GetTotalAllocatedBytes(true)](https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalallocatedbytes?view=net-10.0) で全スレッドのマネージド割り当てを測ります。
`monoused` は [Profiler.GetMonoUsedSizeLong](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/profiling/profiler/getmonousedsizelong) が返すヒープ使用量の変化です。
後者では GC を手動にし、小さなオブジェクトの割り当てでカウンターが何バイト単位で動くかを確認します。
両方ともプロセス内の他の処理で増える可能性があります。

### メモリの増分

`mem` では、入力と対象を用意した後を基準に、作成から30フレーム後の増分を件数で割ります。
以下は測る範囲が重なるため、足し合わせると二重に数えるおそれがあります。

| CSV の指標 | 示す範囲 |
| --- | --- |
| `mem_managed_per_tween_B` | [GC.GetTotalMemory(true)](https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalmemory?view=net-10.0) で取得したマネージドヒープの使用量 |
| `mem_native_per_tween_B` | [Profiler.GetTotalAllocatedMemoryLong](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/profiling/profiler/gettotalallocatedmemorylong) が返す Unity 内部のアロケーターの使用量。Tween のネイティブ配列以外の影響も受けます |
| `mem_private_per_tween_B` | Windows がプロセスに対してコミットした[プライベートメモリ](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-process_memory_counters_ex)。確保済みの領域の再利用やプロセス内の他の処理も反映されます |

`#nativeprobe` には、1 MiB の NativeArray を作る前後で Unity のカウンターがどれだけ動いたかを記録します。
Profiler が使えずカウンターが動かない環境では、0 を増加なしと解釈できません。
`retained_*` は終了とリセットから3フレーム後の増分で、件数では割っていません。
終了後も次の再生に備えて持つ領域を含みます。

## 同じ入力で Bind と Play を照合する

冒頭の `results-main` と `results-generated` を使います。両実行でシード、起動順、条件、プレイヤーをそろえます。
この照合では `fixed` と偶数個の入力を使い、行は `run`、`t1`、`t3`、`churn` から選びます。

```powershell
py -B compare_bindings.py binding-check --standard results-main --generated results-generated
```

同じ条件で測った LitMotion 2回分、Bind、Play の4組の出力を照合します。
`inputs.csv` にシードごとの起動順と時間、300フレーム目の書き込み先から数えた値の型別の件数を出力します。
全成分が0の対象は型を判断できないため `zero` に数えます。`churn` は途中で型が変わるため件数を空欄にします。

`summary.csv` の `lit_repeat_over_lit` は同じ LitMotion をもう一度測ったときの時間比です。
`lit_median_absolute_relative_change` は入力ごとに比が1からどれだけ離れたかを絶対値にしてから取った中央値です。
`play_over_bind` は生成した Play と通常の Bind の時間比です。異なる時間帯の測定なので、同じ LitMotion の再測定のばらつきも併せて確認します。

## 待機と起動順の影響を比較する

冒頭の `results-main` と、上の例で作った4つの対照を比べます。入力、実行ファイル、設定、起動順を検証してから結果を書き出します。
主測定が12シードなら、対照は先頭6シードなど、先頭から偶数個を使います。
通常の Bind と生成した Play は別に比較します。

```powershell
py -B compare_protocols.py protocols --fixed results-main --reverse reversed --continuous continuous --legacy legacy --paced paced
```

`measurements.csv` には入力ごとの時間、定常計測を始めるまでの Update 回数、時間の比が入ります。
`summary.csv` は入力ごとの比の中央値と範囲です。
`*_rerun` は同じ実装と入力で、起動順を反転した再測定を初回の測定で割った値です。
`*_second_over_first` は、その実装が後に起動したときの値を先に起動したときの値で割ります。
別の時間帯の実行も含むため、順番だけが差の原因とは断定できません。

## 記録と検証

各ディレクトリの `plan.json` に測定条件、`runs.jsonl` に起動順と引数、`sources-*.txt` にビルドの情報を保存します。
240秒経過してもプレイヤーが終了せず、CSV にデータがない場合に限り、`timeouts` に失敗した起動の記録を残して同じ引数でもう1回試します。
完了した計測や出力が一致しなかった計測を自動でやり直すことはありません。
`mix` では30フレーム後、300フレーム後、定常更新の末尾で出力をバイト単位で比較します。
各出力について、対象1件につき18個の float を検証します。
`pairs` では各反復の末尾にプレイヤー内で照合します。
メモリ専用の測定では、30フレーム後に値が変わったことと、値の合計が両実装で一致することを確認します。個別の値のバイナリは保存しません。

`--verify` は保存したデータから再集計します。
既存の集計、起動記録、出力の比較、ハッシュを検証し、結果に違いがあれば失敗します。
`mix` の個々の時間は各起動の CSV の `#samples_` で始まる行に残り、外れ値も含めて中央値と95パーセンタイル値を再計算できます。
検証用に別の場所に移すときも、出力ディレクトリ自体の名前は変更しないでください。

## 各フレームの値と状態を検証する

```powershell
py -B check_bulk.py agreement --tag bulk --seeds 117,2341
py -B check_bulk.py agreement --verify
```

この検査では、別々の手動時計で同じ入力を進めます。
作成直後と1,500フレームの各更新後に、再生中かどうかと、各対象の18個の値のビット表現が一致するかを調べます。
各値は有限であることも確認します。
再生成以外の行では一時停止、再生速度の変更、前後へのシーク、キャンセルを挟み、操作直後にも照合します。
再生成の行では、終了した枠にのみ新しい Tween を作成します。
この検査の実行時間はベンチマークに含めません。
`--verify` では記録されたシナリオ、操作回数、起動時の引数、集計、ハッシュを再検査します。全フレームの値の比較はプレイヤーの実行中に行います。

### 実際の PlayerLoop で毎フレーム照合する

`--player-loop` では同じプロセスに両方のライブラリを読み込み、両方の Update が終わるたびに値と状態を照合します。
1,000件の6型混合に加え、5,000件を超える条件や2種類の書き込み先も検査します。
入力が同じなら、完了通知の回数も同じでなければなりません。
手動時計で使う型の事前登録は行いません。時間を比較する起動とも分けます。

```powershell
py -B check_bulk.py ticks --tag bulk --player-loop
py -B check_bulk.py ticks-generated --tag bulk --player-loop --binding generated
py -B check_bulk.py ticks --verify
py -B check_bulk.py ticks-generated --verify
```

### GC の実行中も照合する

CoreCLR では、別のスレッドから繰り返し GC を要求し、数値型をまとめて並列処理する場合やカーブを評価する場合を検査できます。
この実行では、各フレームの値に加えて、GC を要求した回数と最大世代のコレクション回数を `#gc_stress` に記録します。
どちらかが2回未満なら検査は失敗します。個々の配列が移動したかどうかは判定できません。

```powershell
py -B check_bulk.py gc-check --tag bulk --backends CoreCLR --gc-stress --frames 500
py -B check_bulk.py gc-check --verify
```

## 従来の MMotion を2つのビルドで比較する

`check_small.py` は、両方のビルドで `MeatMotion.MMotion` を選びます。
計測条件と出力を対応させ、ビルドの変更が従来の API に及ぼす影響を調べます。

最初に、入力のシードを指定できる旧版（この比較では `970d2b7`）で、ビルド時の `-Suffix` を `'-before'` にします。
別の作業ツリーを使う場合は、できた `Build-IL2CPP-before` と `Build-CoreCLR-before` を、現行の Audit プロジェクトにフォルダーごとコピーします。
現行版は冒頭の手順で `-Suffix '-bulk'` としてビルドします。

```powershell
py -B check_small.py small-check --before before --after bulk --seeds 117,2341
py -B check_small.py small-check --verify
```

`summary.csv` の `ratio` は、同じ入力の現行版を旧版で割った比の中央値です。
旧版と同じく、この対照試験だけは両者とも従来の `timeScale` による待機を使います。
旧版は保存したビルドのハッシュ、現行版は実行ファイルとソースの両方を照合します。
従来の MMotion では起動直後の処理にバックグラウンドでの準備が重なることがあります。
この場合は該当する初期の割り当てだけを `unavailable.tsv` に記録します。初期の時間と定常時間はすべて集計します。

## 比較グラフを作る

```powershell
py -B report_bulk.py report results-main
Start-Process .\report\index.html
```

複数の測定結果をまとめるには、`results-main` の後に別の出力ディレクトリを並べます。
集計前に各ディレクトリを再検証し、Runtime のハッシュと同じバックエンドのビルドが一致することを確認します。
新しい出力先に、単独で開ける `index.html`、全指標を含む `summary.csv`、ビルドと入力の記録 `runs.json` を作成します。

CoreCLR の JIT カウンターがある場合、`jit-windows.csv` に起動ごとのコンパイル数と合計時間を区間別に記録します。

`alloc` の測定がある場合、`allocation-windows.csv` に各起動の計測方法、カウンターが増えたときのバイト数、初期と後半のフレーム数、最後に有効だった件数を記録します。

同じ `mem` の測定で複数の件数を指定すると、`memory-delta.csv` も作ります。
たとえば64,000件と128,000件を測った場合、同じ入力ごとに総量の差を64,000で割り、追加の1件当たりの増分を求めます。
符号も含めた増分を保存します。分母が正で、分子が0以上のときだけ比を求めます。

グラフの比は、同じ入力での Bulk の値を LitMotion の値で割ったものです。
点は比の中央値、横線は最小値から最大値までの範囲を示します。
両実装の絶対値の列には、それぞれの中央値を示します。
分母が0のときやメモリの差分が負のときは比を表示しません。
その場合、遅い条件を抽出する際には絶対値の中央値を比較します。
各行を開くと入力ごとの値が分かります。
画面の CSV ボタンで、現在の表示範囲を保存できます。
