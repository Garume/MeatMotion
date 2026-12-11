# MeatMotionのよくある質問

Unityへの導入、LitMotionとの性能差、シーケンスの挙動を、測定条件とAPIの実装に沿って説明します。

## LitMotionより速いのはどのケースですか？

64,000個のfloatを更新したとき、描画を含むフレーム時間の中央値はMeatMotionが **1.727 ms**、LitMotion 2.0.2が **2.292 ms** でした（Releaseビルド）。容量とターゲットを事前に用意した条件で、同じ件数のTweenを一括で生成・バインドする時間は、それぞれ4.946 msと11.565 msです。何も用意せず両方を同じAPIで動かした場合は、UnityのPlayerLoopで、floatのTweenの生成はどのランタイムでもLitMotionより速く、Vector3・ColorのTweenと、MonoでのTransformのTweenの一部の項目では遅くなりました（最大1.6倍）。フレーム時間のP95は3.146 msと3.398 msでした。[7ライブラリの比較と条件](benchmark.md)

どの場合でも速いわけではありません。同じAPIで動かした監査では、IL2CPPで終わるたびに作り直すVector3 TweenやCoreCLRで遅延付きでループするVector3 Tweenが64,000個ある場合（最大7%）、Vector3・ColorのTween 64,000個の生成と最初の更新（ここでページを組み立てます、最大1.6倍）、プロセスで初めてその処理を通るとき（1回だけ0.1〜0.7 ms）に、MeatMotionのほうが遅くなりました。値のTween 1個あたりのマネージドメモリも多く使います。[監査の結果](benchmark.md)

## Unity 6.3で使えますか？

配布パッケージの最低バージョンはUnity 6000.3です。Unity 6000.3.29f1の新規プロジェクトで、導入例のCubeがローカルX座標5に到達することをPlay Modeで確認しました。比較ベンチマークはMyMotionの要件に合わせてUnity 6000.6.5f1で実行しています。[導入ガイド](start.md)

## LitMotionのコードはそのまま使えますか？

`LMotion` を `MMotion` に変更し、名前空間とasmdefの参照先を切り替えます。setterの中から同じフレームの後続Tweenをシークする場合は挙動が変わります。シーケンス親子は同じライブラリにそろえてください。[移行ガイドとテスト結果](migration.md)

## シーケンスを組むと位置が一瞬飛ぶのはなぜですか？

通常はBindした時点で開始値を書き込みます。後から再生する子Tweenが同じプロパティを使う場合、その子のビルダーにWithImmediateBind(false)を設定してからBindしてください。[再現できる移動の例](sequence.md) · [WithImmediateBind](api:MotionBuilder`3#WithImmediateBind)

## ゲームがポーズ中でもUIを動かすには？

ビルダーにWithScheduler(MotionScheduler.UpdateIgnoreTimeScale)を指定します。Updateフェーズで、Time.timeScaleの影響を受けない経過時間を使用します。手動の時計でテストしたい場合はManualMotionDispatcherを使えます。[スケジューラ一覧](api:MotionScheduler) · [手動更新API](api:ManualMotionDispatcher)

## シーケンスを今の値で止めるには？

再生中のシーケンス全体を現在の値で止めるには、Runが返す親ハンドルのCancelを呼びます。有限のシーケンスを終端まで進める操作はCompleteです。既に止まっている可能性がある場合はTryCancelかTryCompleteの戻り値で結果を確認できます。[MotionHandle.Cancel](api:MotionHandle#Cancel) · [MotionHandle.TryComplete](api:MotionHandle#TryComplete)

## 文字が変わらないフレームでもテキストを書き直さないようにするには？

BindToTextは、LitMotionと同じく毎フレームテキストを書き込みます。タイプライター演出や、"{0:0}"のような書式で表示する数値では、表示が変わらないフレームでもTextMeshProのメッシュが作り直されます。Bindの前にMotionTextSettings.SkipUnchangedTextをtrueにすると、それ以降に作るBindToTextは表示する文字列が変わったときだけ書き込みます。TextMeshProのテキスト256個の計測では、タイプライターが1フレーム4.18 msから0.89 ms、数値が1.37 msから0.21 msになりました。ただし、ほかのコードがテキストを書き換えても、値が次に変わるまで上書きしません。[MotionTextSettings](api:MotionTextSettings)
