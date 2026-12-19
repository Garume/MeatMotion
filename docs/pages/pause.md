# タイムスケールとポーズ、手動時計

Time.timeScaleでゲーム全体を止める、特定のTweenだけ動かし続ける、1つのハンドルだけ止める、リプレイやテストのために時刻を自分で進める、の方法をまとめます。

| 目的 | 呼び出し | 止まるもの |
| --- | --- | --- |
| ゲームをポーズする | Time.timeScale = 0 | MotionScheduler.Updateなどスケール時間のスケジューラのTween |
| ポーズ中もUIを動かす | WithScheduler(MotionScheduler.UpdateIgnoreTimeScale) | なし。非スケール時間で進みます |
| 1つのTweenやシーケンスを止める | handle.PlaybackSpeed = 0 | そのハンドルだけ |
| 自分で作ったworldを止める | world.Tickを呼ばない | そのworldに登録したすべてのTween |
| 固定の刻みでリプレイ・テストする | dispatcher.Update(deltaTime) | Updateを呼ぶまで何も進みません |

## Time.timeScaleと既定の時計

WithSchedulerを呼ばないTweenは、MotionScheduler.DefaultScheduler（既定ではMotionScheduler.Update）で更新されます。UpdateフェーズでTime.timeAsDoubleの変化分だけ進むため、Time.timeScaleの影響を受けます。0.5なら半分の速さになり、0ならその位置で止まります。接尾辞のないほかのスケジューラ（MotionScheduler.PreLateUpdateやMotionScheduler.FixedUpdateなど）もスケール時間を使うので、同じように止まります。[MotionScheduler](api:MotionScheduler) · [更新タイミングと手動時計](clocks.md)

## ゲームのポーズ中もUIを動かす

Bindの前に、接尾辞IgnoreTimeScaleのスケジューラを選びます。MotionScheduler.UpdateIgnoreTimeScaleは同じUpdateフェーズでTime.unscaledTimeAsDoubleを使って更新するため、Time.timeScaleが0でもポーズメニューが動きます。MotionScheduler.UpdateRealtimeなどのRealtime系は、代わりにTime.realtimeSinceStartupAsDoubleを使います。

```csharp
Time.timeScale = 0f;

MMotion.Create(0f, 1f, 0.25f)
    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
    .BindToColorA(menuBackground);
```

スケジューラはBindした時点で決まります。変更するには、Tweenをキャンセルして新しくBindし直します。[UpdateIgnoreTimeScale](api:MotionScheduler#UpdateIgnoreTimeScale) · [WithScheduler](api:MotionBuilder`3#WithScheduler)

## ゲーム全体ではなく1つのハンドルを止める

BindやRunが返すハンドルのPlaybackSpeedを0にすると止まり、1に戻すと再開します。Time.timeScaleはその上からかかります。シーケンスでは親ハンドルに設定してください。シーケンスの子に設定するとInvalidOperationExceptionになります。速度が0の間もハンドルはアクティブなままで、IsPlayingはtrueを返し、awaitは待ち続けます。

```csharp
var handle = MMotion.Create(0f, 5f, 2f).BindToLocalPositionX(transform);

handle.PlaybackSpeed = 0f; // 一時停止
handle.PlaybackSpeed = 1f; // 同じ時刻から再開
```

MotionWorld.DefaultのTweenをまとめて止めるAPIはありません。Time.timeScaleを使うか、ハンドルをリストに保持してそれぞれのPlaybackSpeedを設定するか、グループを自分で作ったMotionWorldに登録してTickを呼ぶのをやめます。[PlaybackSpeed](api:MotionHandle#PlaybackSpeed) · [MotionWorld.Tick](api:MotionWorld#Tick)

## ManualMotionDispatcherで固定の刻みで進める

WithScheduler(dispatcher.Scheduler)で登録したTweenは、dispatcher.Update(deltaTime)を呼んだときだけ進みます。dispatcherのTweenは、本来の時間の種類にかかわらずすべて同じ差分を受け取るため、Time.timeScaleの影響を受けません。1f / 60fのような固定の刻みを使えば、同じフレームを再現したり、テストで値を確かめたりできます。MotionScheduler.ManualはManualMotionDispatcher.Defaultのスケジューラです。

```csharp
var dispatcher = new ManualMotionDispatcher();
var handle = MMotion.Create(0f, 10f, 1f)
    .WithScheduler(dispatcher.Scheduler)
    .BindToLocalPositionX(transform);

for (int frame = 0; frame < 30; frame++)
    dispatcher.Update(1.0 / 60.0); // handle.Timeは約0.5になります
```

dispatcher.Timeに値を設定すると、現在の時刻との差分だけ進みます。Resetはコールバックを呼ばずにdispatcherのTweenを取り除き、時刻を0に戻します。[ManualMotionDispatcher.Update](api:ManualMotionDispatcher#Update) · [ManualMotionDispatcher.Reset](api:ManualMotionDispatcher#Reset)

## ポーズ中の時刻

handle.TimeはTween自身の再生位置です。更新のたびに時計の差分にPlaybackSpeedを掛けた値が加わるため、Time.timeScaleやPlaybackSpeedが0の間、Tickを呼ばない間、dispatcherのUpdateを呼ばない間は変わりません。ポーズが終わると同じ値から進み、ディレイ、ループ、完了のコールバックもそれに従います。ManualMotionDispatcher.TimeはUpdateを呼んだときか、値を設定したときだけ変わります。ポーズ中にhandle.Timeを設定するとその時刻へシークして値を書き込み、Tweenが再び進むまでその位置にとどまります。[MotionHandle.Time](api:MotionHandle#Time) · [ManualMotionDispatcher.Time](api:ManualMotionDispatcher#Time)
