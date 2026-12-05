# 更新タイミングと手動時計

通常の再生には既定のUpdateを使います。ポーズ中も動くUI、物理更新、フレームに依存しないテストでは、Bind前にスケジューラを選びます。

| 目的 | 登録先 | 更新方法 |
| --- | --- | --- |
| ゲーム内の通常演出 | MotionScheduler.Update | Updateフェーズのスケール時間 |
| ポーズ中のUI | MotionScheduler.UpdateIgnoreTimeScale | 同じフェーズの非スケール時間 |
| 物理ステップに合わせる | MotionScheduler.FixedUpdate | FixedUpdateのスケール時間 |
| Editor拡張で再生する | EditorMotionScheduler.Update | Editor更新。Editor用asmdefから参照 |
| 外部から秒数を供給する | 新しいMotionWorld | world.Tick(deltaTime) |
| 型別の手動ストレージを使う | ManualMotionDispatcher.Scheduler | dispatcher.Update(deltaTime) |

## MotionWorldを使ったテスト

`WithScheduler(world)` で登録したTweenだけを、`Tick(0.25)` で0.25秒進めます。別のworldで止まっているTweenは進みません。正の再生速度で逆方向の位置を確認するには、ルートハンドルのTimeに時刻を設定します。MotionWorld.Tickは負の差分、NaN、無限大を受け付けません。[実行例と宣言](api:MotionWorld#Tick) · [Timeでシークする](api:MotionHandle#Time)

## 途中から手動Dispatcherに登録する場合

ManualMotionDispatcherは値型・オプション・アダプターの組み合わせごとにworldを用意します。時計を進めた後で初めて使う組み合わせは時刻0から始まり、最初の更新でDispatcherの現在時刻との差をまとめて進みます。

異なる型のTweenを同じ0秒から比較するテストでは、先に対象をすべて登録してから最初のUpdateを呼びます。テストごとに新しいDispatcherを作る方法もあります。[ManualMotionDispatcher.Update](api:ManualMotionDispatcher#Update) · [PlayerLoopの全スケジューラ](api:MotionScheduler)
