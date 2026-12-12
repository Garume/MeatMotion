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
測定前に、標準の比較で用いる ForkLib と LitLib の API 呼び出しを行ごとに照合します。
名前空間のインポート、クラス名、結果のラベルをそろえ、空行とコメント行を除いて違いがあれば停止します。
各測定の出力先には、空白を含まない新しいディレクトリ名を指定します。
ビルドを別プロジェクトに置いた場合は `--project` でその Audit プロジェクトを指定できます。

標準の6シードで上のコマンドを実行すると、2バックエンド × 4行 × 3件数 × 6シード × 2ライブラリの288起動になります。
最初に短時間で動作を確認するには、例えば `py -B run_bulk.py smoke --tag bulk --mode mix --rows run --counts 1000 --seeds 117` を使います。
同じ端末で同時に複数の測定を走らせると、CPU の競合が結果に影響します。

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

`mix`、`pairs`、`alloc` では、上の4行と型の番号で構成した行を選べます。
`ui` の5行に加え、`mem` の3行、`info` と `scale` の数値や Transform を扱う行も使えます。
`ui-fade` は完了通知、`ui-move` はハンドルの `await` を含みます。
`ui-move-scale` は同じ RectTransform でワールド座標とローカルスケールを同時に動かします。どちらも `Vector3` で、2種類の書き込み先が交互に並びます。件数は項目数で、1項目当たり2本の Tween が動きます。
状態を複数渡す行やカスタムカーブなど、専用の呼び出しを用意していない行を選ぶと停止します。

ビルドにはジェネレーターの DLL と Unity のインポート設定のハッシュも記録します。
生成 API の測定では起動時に選んだ実装を `#binding` に記録します。
`--verify` は起動記録と実際の実装が対応しているか調べ、`report_bulk.py` は2種類の API が混在する入力を拒否します。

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
各シード内では条件の順番をシャッフルします。
ライブラリの Update の前後に時刻を記録し、必要な場合はそのフレームの再生成などの呼び出し時間を加えます。
描画を無効にした Release プレイヤーで、シミュレーションは1フレームにつき1/60秒進めます。
数値はライブラリの処理時間であり、ゲーム全体の FPS には直接換算できません。

| 指標 | 計測時点 |
| --- | --- |
| `cold_create_first_us` | このプロセスで最初の作成と初回更新。コードの初期化コストを含む |
| `frame_med_us` | 作り直した後の60〜299フレーム目の中央値。先頭を0と数える |
| `steady_frame_med_us` | 再生が330フレーム進んだ後の240フレームの中央値 |
| `steady_frame_p95_us` | 同じ240フレームを昇順に並べ、先頭から228番目の値 |
| `create_first_steady_us` | 定常更新の計測後に作り直した1回分の作成と初回更新 |
| `create_first_repeat_med_us` | さらに作り直して各回の作成時間と初回更新時間を足し、合計の中央値を計算。既定は15回 |

300フレーム後、最初の作成から2秒に達するまでは `timeScale` を0にして待ちます。
その後30フレーム進めてから定常更新を測ります。
この待機は CoreCLR のコンパイル時間を考慮したものです。
初期の時間も記録し、定常時と区別します。

同じ入力の各回で Bulk の所要時間を LitMotion の所要時間で割り、その比の中央値を `summary.csv` の `ratio` に記録します。
1未満なら Bulk の方が短いことを示します。
`lit` と `fork` はそれぞれの絶対時間の中央値なので、両列を割った値は `ratio` と異なることがあります。
単位が `_us` ならマイクロ秒です。
ゼロ除算になる場合などは比を空欄にして、絶対値を残します。

## 条件を変える

```powershell
py -B run_bulk.py states --tag bulk --mode mix --rows s2,s3,curve --counts 500,1000,2000
py -B run_bulk.py workers --tag bulk --mode mix --rows run,t1 --counts 1000,4096 --workers 2,4
py -B run_bulk.py edges --tag bulk --mode pairs --rows run,t3,t1,churn,0000012345,222234,455 --counts 19,73,257,491,743,997,1000,1031,1477,1951,2053,4096,9833,50000 --repeats 10 --frames 128
py -B run_bulk.py components --tag bulk --mode ui --rows ui-fade,ui-move,ui-pulse,ui-screen --counts 16,256
py -B run_bulk.py objects --tag bulk --mode info --rows transform-roots,transform-shared,delay-loop-cancel,interactive --counts 256,4096
py -B run_bulk.py events --tag bulk --mode validation --rows natural-oncomplete,natural-await,natural-asyncawait,ui-loopcallback --counts 256,4096
py -B run_bulk.py many --tag bulk --mode scale --rows transform-mixed --counts 4096
py -B run_bulk.py gc --tag bulk --mode alloc --rows run,churn,curve --counts 1000
py -B run_bulk.py memory --tag bulk --mode mem --rows v3-ui,ui-mixed --counts 64000,128000
```

`pairs` は同じプロセス内で双方を手動更新する診断用の測定です。
同じ入力を各2回予熱してから、計測順を交互に変えて比較します。
シードごとに繰り返しの比の中央値を求め、その後でシード間の中央値を計算します。
PlayerLoop とはジョブの待ち時間が異なるため、結果は別に集計します。
`churn` の手動比較だけは、再生成に使う型を両者とも時刻ゼロで一度登録し、リセットしてから測ります。
途中で新しい型を登録したときの時計の扱いが異なるためです。
その差は [AuditPairs.cs](Assets/Audit/AuditPairs.cs) で別に確認し、`#late_registration` に保存します。

`ui`、`info`、`validation`、`scale`、`mem` は同じシナリオを繰り返します。
これらの条件では、シード数が独立起動の反復数に当たります。
`ui-screen` の件数は項目数で、各項目には3本の Tween があり、動いていないフレームも含みます。
`alloc` は割り当てを確認するための独立した起動です。
CoreCLR では割り当て総量を、IL2CPP では手動 GC に切り替えた上でヒープ使用量を読みます。
IL2CPP の 0 B は、測定の分解能内で増加がなかったという意味です。
`mem` ではマネージドメモリ、ネイティブメモリ、プロセスのプライベートバイトを分けて確認します。

## 記録と検証

各ディレクトリの `plan.json` に測定条件、`runs.jsonl` に起動順と引数、`sources-*.txt` にビルドの情報を保存します。
240秒経過してもプレイヤーが終了せず、CSV にデータがない場合に限り、`timeouts` に失敗した起動の記録を残して同じ引数でもう1回試します。
完了した計測や出力が一致しなかった計測を自動でやり直すことはありません。
`mix` では30フレーム後、300フレーム後、定常更新の末尾で出力をバイト単位で比較します。
各出力について、対象1件につき18個の float を検証します。
`pairs` では各反復の末尾にプレイヤー内で照合します。
メモリ専用の測定は値の変化を確認し、出力ファイルは作りません。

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

## 比較グラフを作る

```powershell
py -B report_bulk.py report results-main
Start-Process .\report\index.html
```

複数の測定結果をまとめるには、`results-main` の後に別の出力ディレクトリを並べます。
集計前に各ディレクトリを再検証し、Runtime のハッシュと同じバックエンドのビルドが一致することを確認します。
新しい出力先に、単独で開ける `index.html`、全指標を含む `summary.csv`、ビルドと入力の記録 `runs.json` を作成します。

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
