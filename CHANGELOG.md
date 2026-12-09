# Changelog

## Unreleased

- Performance: Vector2/3/4 and Color tweens with delays, loops and yoyo stay on batched pages, each with its own timeline; large pages are evaluated ahead on Burst workers. Tweens with a loop callback (`WithOnLoopComplete`) now stay on pages too; the page calls the callback after writing the value.
- Behavior change: a handle to a tween that ended during an update stays readable until the end of that update, as in LitMotion; before, it stayed readable until the next update. After that, `Duration`, `Time` and the other properties throw.
- Benchmarks: `benchmarks/Audit` runs MeatMotion and LitMotion with the same API, including the rows where MeatMotion is slower.

## 0.2.0

- Performance: float pages stay on the batched path when bindings have different durations, end, are cancelled, or one root uses another playback speed, time kind or motion kind. In those workloads a Mono Release player ticks 50–88% faster. `EnsureStorageCapacity` allocates storage at once only for the Update phase; other phases allocate when they first schedule that type (−87.5% managed memory for a 64,000-slot float + Vector3 reservation).
- Performance: typed bindings with a class target (`BindToPosition`, `Bind(state, setter)` and so on) share one track type per value type, so creating them into reserved storage allocates nothing and different target types can share a page.
- Fix: TextMeshPro character animation advanced outside the Update phase (`ManualMotionDispatcher.Update`, `MotionWorld.Tick`, other PlayerLoop phases) reached the mesh one frame late. It now updates in the same frame.
- New: `MotionTextSettings.SkipUnchangedText` (default `false`). `BindToText` bindings created while it is `true` write only when the shown string changes, so TextMeshPro, uGUI `Text` and UI Toolkit `TextElement` stop rebuilding unchanged text.

No breaking API changes.

## 0.1.1

- Package metadata: added `documentationUrl`, `changelogUrl` and `licensesUrl`, and expanded the keyword list for discoverability.
- README: added OpenUPM install instructions, a comparison table, documentation and contributing sections, and a Japanese translation of the same structure.
- Documentation site: added a star button to the home page and footer.

No runtime or API changes since 0.1.0.

## 0.1.0

First public release.

- Seekable sequences with `Append`, `Join`, `Insert` and `AppendInterval`; set `sequence.Time` to move every child to that moment.
- LitMotion 2.0.2-compatible API. All 149 ported upstream tests pass.
- Burst-job update path, optional UniTask, R3 and UniRx integrations, awaitable handles, PlayerLoop phase selection and manual clocks.
- Benchmarks against LitMotion, MyMotion, PrimeTween, DOTween, LeanTween and Unity Tweens.
