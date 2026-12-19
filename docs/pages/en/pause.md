# Time scale, pause and manual clocks

Pause a whole game with Time.timeScale, keep chosen tweens moving, pause a single handle, or drive time yourself for replays and tests.

| Task | Call | What stops |
| --- | --- | --- |
| Pause gameplay | Time.timeScale = 0 | Tweens on MotionScheduler.Update and other scaled schedulers |
| Keep UI moving during that pause | WithScheduler(MotionScheduler.UpdateIgnoreTimeScale) | Nothing: the tween reads unscaled time |
| Pause one tween or sequence | handle.PlaybackSpeed = 0 | Only that handle |
| Pause a world you created | Stop calling world.Tick | Every tween scheduled on that world |
| Replay or test with fixed steps | dispatcher.Update(deltaTime) | Nothing moves until you call Update |

## Time.timeScale and the default clock

Unless you call WithScheduler, a tween uses MotionScheduler.DefaultScheduler, which is MotionScheduler.Update. It advances in the Update phase by the change in Time.timeAsDouble, so Time.timeScale scales it: 0.5 plays at half speed and 0 holds every such tween where it is. The other schedulers without a suffix, such as MotionScheduler.PreLateUpdate and MotionScheduler.FixedUpdate, also read scaled time and stop with it. [MotionScheduler](api:MotionScheduler) · [Update phase and clocks](clocks.md)

## Keep UI moving while the game is paused

Select a scheduler with the IgnoreTimeScale suffix before Bind. MotionScheduler.UpdateIgnoreTimeScale updates in the same Update phase from Time.unscaledTimeAsDouble, so a pause menu animates while Time.timeScale is 0. The Realtime schedulers, such as MotionScheduler.UpdateRealtime, read Time.realtimeSinceStartupAsDouble instead.

```csharp
Time.timeScale = 0f;

MMotion.Create(0f, 1f, 0.25f)
    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
    .BindToColorA(menuBackground);
```

The scheduler is fixed when the tween is bound. To change it, cancel the tween and bind a new one. [UpdateIgnoreTimeScale](api:MotionScheduler#UpdateIgnoreTimeScale) · [WithScheduler](api:MotionBuilder`3#WithScheduler)

## Pause one handle instead of the whole game

Set PlaybackSpeed to 0 on the handle returned by Bind or Run, and back to 1 to resume. Time.timeScale still applies on top of it. For a sequence, set it on the parent handle; a child of a sequence throws InvalidOperationException. While the speed is 0 the handle is still active, IsPlaying returns true, and awaiting it keeps waiting.

```csharp
var handle = MMotion.Create(0f, 5f, 2f).BindToLocalPositionX(transform);

handle.PlaybackSpeed = 0f; // pause
handle.PlaybackSpeed = 1f; // resume from the same time
```

There is no call that pauses every tween in MotionWorld.Default. Use Time.timeScale, keep the handles in a list and set PlaybackSpeed on each, or schedule the group on a MotionWorld of your own and stop calling Tick on it. [PlaybackSpeed](api:MotionHandle#PlaybackSpeed) · [MotionWorld.Tick](api:MotionWorld#Tick)

## Advance by a fixed delta with ManualMotionDispatcher

A tween scheduled with WithScheduler(dispatcher.Scheduler) moves only when you call dispatcher.Update(deltaTime). Every tween on the dispatcher receives the same delta, whichever time kind it would have used, so Time.timeScale does not affect it. Use a fixed delta such as 1f / 60f to replay the same frames or to check values in a test. MotionScheduler.Manual is the scheduler of ManualMotionDispatcher.Default.

```csharp
var dispatcher = new ManualMotionDispatcher();
var handle = MMotion.Create(0f, 10f, 1f)
    .WithScheduler(dispatcher.Scheduler)
    .BindToLocalPositionX(transform);

for (int frame = 0; frame < 30; frame++)
    dispatcher.Update(1.0 / 60.0); // handle.Time is now about 0.5
```

Setting dispatcher.Time to a value advances by the difference from the current time. Reset removes the dispatcher's tweens without running their callbacks and sets its time back to 0. [ManualMotionDispatcher.Update](api:ManualMotionDispatcher#Update) · [ManualMotionDispatcher.Reset](api:ManualMotionDispatcher#Reset)

## Time while paused

handle.Time is the tween's own playback position. Each update adds the clock's delta multiplied by PlaybackSpeed, so it does not change while Time.timeScale or PlaybackSpeed is 0, while you stop calling Tick, or while you stop calling Update on a dispatcher. After the pause it continues from the same value, and the delay, loops and completion callbacks follow it. ManualMotionDispatcher.Time changes only in Update, or when you set it. Setting handle.Time while paused seeks the tween and writes the value at that time; it stays there until the tween advances again. [MotionHandle.Time](api:MotionHandle#Time) · [ManualMotionDispatcher.Time](api:ManualMotionDispatcher#Time)
