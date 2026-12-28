# MeatMotion questions and answers

Find the measured performance difference, the minimum Unity version, and the calls that control how a tween starts and stops.

## When is MeatMotion faster than LitMotion?

With 64,000 distinct float properties animating, median frame time was **1.727 ms** with MeatMotion and **2.292 ms** with LitMotion 2.0.2 on a Release player. Creating and binding all 64,000 tweens took 4.946 and 11.565 ms respectively. Frame-time P95 was 3.146 ms and 3.398 ms respectively. [Seven-library comparison](benchmark.md)

## Does it run on Unity 6.3?

The UPM package requires Unity 6000.3 or later. In a new Unity 6000.3.29f1 project, a Play Mode test confirmed that the quickstart Cube reached local X = 5. The library comparison ran on 6000.6.5f1 to meet MyMotion's requirement. [Install and run the sample](start.md)

## Can I keep existing LitMotion calls?

Change `LMotion` to `MMotion` and update namespaces and assembly references. A setter that seeks another motion scheduled later in the same frame can produce a different time. Keep parent sequences and their children in the same library. [Migration and coverage](migration.md)

## Why does a target jump before its sequence starts?

Binding normally writes the start value immediately. When a later child writes the same property, use WithImmediateBind(false) on that builder before you bind it. [Sequence example](sequence.md) · [WithImmediateBind](api:MotionBuilder`3#WithImmediateBind)

## Can a UI tween keep playing while the game is paused?

Use WithScheduler(MotionScheduler.UpdateIgnoreTimeScale) to update with unscaled time in the Update phase. For a clock you advance yourself, use ManualMotionDispatcher. [Scheduler choices](api:MotionScheduler) · [Manual dispatcher](api:ManualMotionDispatcher)

## How do I pause one tween, or advance time by hand?

Set PlaybackSpeed to 0 on its handle, or on the parent handle of a sequence, and back to 1 to resume. Time.timeScale = 0 stops every tween on a scaled scheduler such as the default MotionScheduler.Update. For replays and tests, schedule on a ManualMotionDispatcher and call Update with a fixed delta. [Time scale, pause and manual clocks](pause.md) · [PlaybackSpeed](api:MotionHandle#PlaybackSpeed)

## How do I stop a sequence at its current value?

Call Cancel on the parent handle returned by Run. Complete seeks a finite sequence to its end. If it might have already stopped, TryCancel and TryComplete report whether the operation succeeded. [MotionHandle.Cancel](api:MotionHandle#Cancel) · [MotionHandle.TryComplete](api:MotionHandle#TryComplete)

## How do I keep BindToText from rewriting text that has not changed?

Like LitMotion, BindToText writes the text every frame. For a typewriter effect, or a number shown with a format such as "{0:0}", TextMeshPro rebuilds the mesh even on frames where the shown text stays the same. Set MotionTextSettings.SkipUnchangedText to true before binding, and BindToText bindings created from then on write only when the shown string changes. With 256 TextMeshPro texts, a typewriter went from 4.18 ms to 0.89 ms per frame and a number from 1.37 ms to 0.21 ms. A text changed by other code is then not overwritten until the bound value changes. [MotionTextSettings](api:MotionTextSettings)
