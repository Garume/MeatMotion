# <img src="docs/assets/mark.webp" alt="" height="44"> MeatMotion

> [!CAUTION]
> **We apologize. MeatMotion contains benchmark hacks: it was tuned for the benchmark figures and is not optimized for real use cases. This was our mistake.**
>
> **Please do not use MeatMotion. The benchmark figures in this repository and on the site, and every claim that it is faster than LitMotion or other libraries, cannot be relied on.**

This checkout also contains [MeatMotion.Bulk](src/MeatMotion/Assets/MeatMotion/BULK.md), an experimental fork of LitMotion.
The `MMotion` examples and historical measurements below cover the original runtime.

**Seekable tweens for Unity, with a LitMotion-compatible API.**

[![OpenUPM version](https://img.shields.io/openupm/v/com.garume.meat-motion?label=openupm&color=blue)](https://openupm.com/packages/com.garume.meat-motion/)
[![OpenUPM downloads](https://img.shields.io/openupm/dm/com.garume.meat-motion?label=downloads)](https://openupm.com/packages/com.garume.meat-motion/)
[![GitHub stars](https://img.shields.io/github/stars/Garume/MeatMotion?style=flat)](https://github.com/Garume/MeatMotion/stargazers)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Unity](https://img.shields.io/badge/Unity-6.3%2B-000)
[![docs](https://img.shields.io/badge/docs-meatmotion.garume.work-341e2a)](https://meatmotion.garume.work)

v0.2.0 · [MIT License](LICENSE) · English · [日本語](README_JA.md) · [API reference](docs/README.md#api-reference) · [Migration from LitMotion](docs/pages/en/migration.md) · [Benchmarks](benchmarks/TweenComparison/README.md)

<img src="docs/assets/sequence-seek.gif" alt="A sequence of a move, a fade and a scale is played once, then scrubbed back and forth by setting sequence.Time on its single handle. A timeline shows the Append, Join and Insert intervals and the current time." width="100%">

MeatMotion is a tween library for Unity 6.3 and later. Combine a menu slide and fade into one sequence, then set the parent handle’s `Time` to preview any point in the animation.

## Why MeatMotion

- **One handle owns the whole timeline.** `Append`, `Join` and `Insert` build a sequence; setting `sequence.Time` seeks every child at once, forwards or backwards. That makes scrubbing, recording and replaying UI motion straightforward.
- **Pages and Burst kernels.** Tweens are grouped into pages whose timelines are evaluated by Burst-compiled kernels, on job worker threads when there are many; the main thread then writes the values.
- **A migration, not a rewrite.** The API targets LitMotion 2.0.2: rename `LMotion` to `MMotion` and switch the namespaces. All 149 ported tests pass, and only a few documented differences remain.

## Install

### OpenUPM (recommended)

Add a scoped registry to `Packages/manifest.json`:

```json
{
  "scopedRegistries": [
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.garume"]
    }
  ],
  "dependencies": {
    "com.garume.meat-motion": "0.2.0"
  }
}
```

Or run `openupm add com.garume.meat-motion`. The [OpenUPM page](https://openupm.com/packages/com.garume.meat-motion/) shows the same steps.

### Git URL

In Unity's Package Manager, choose **+ → Install package from git URL** and enter `https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion`. From a local clone, **Install package from disk** with `src/MeatMotion/Assets/MeatMotion/package.json` works as well.

## Move a cube

Save the script below as `MoveCube.cs`, attach it to a Cube, and press Play. Its local X position moves from 0 to 5 in 0.4 seconds.

```csharp
using MeatMotion;
using MeatMotion.Extensions;
using UnityEngine;

public sealed class MoveCube : MonoBehaviour
{
    void Start()
    {
        MMotion.Create(0f, 5f, 0.4f)
            .BindToLocalPositionX(transform)
            .AddTo(gameObject);
    }
}
```

## Sequences

`Append` starts a tween after the previous interval. `Join` starts it alongside the previous interval. `Insert` places it at an absolute time in seconds. Open the `src/MeatMotion` project in Unity Hub and choose **Tools → MeatMotion → Sequence Preview** to scrub a 2.5-second example. [Sequence guide](docs/pages/en/sequence.md)

```csharp
var sequence = MSequence.Create();
sequence.Append(MMotion.Create(0f, 5f, 1f).BindToLocalPositionX(transform));
sequence.Insert(0.75f, MMotion.Create(1f, 0.4f, 0.75f).BindToLocalScaleX(transform));
var handle = sequence.Run();

handle.Time = 1.25; // every child moves to that moment
```

## Performance

> [!CAUTION]
> These figures come from benchmarks that MeatMotion was tuned for (benchmark hacks). They do not show its performance in real use. Please do not use them to choose MeatMotion.

With 64,000 distinct float properties animating, median frame time was **1.727 ms** with MeatMotion and **2.292 ms** with LitMotion 2.0.2. With capacity reserved and targets prepared before the batch, creating and binding all 64,000 tweens took 4.946 and 11.565 ms respectively; with nothing prepared and the same API on both sides, in Unity's player loop, MeatMotion created float tweens faster than LitMotion on every runtime, and some workloads of Vector3 and Color tweens, and of Transform tweens on Mono, more slowly (up to 1.6×) (audit below).

<picture>
  <source media="(max-width: 640px)" srcset="docs/assets/tween-benchmarks-mobile.png">
  <img src="docs/assets/tween-benchmarks.png" alt="Whole-frame and batch creation times for seven Unity tween libraries. The linked benchmark page lists every value." width="100%">
</picture>

Three launches of a Unity 6000.6.5f1 Windows x64 Mono Release Player. These numbers were re-measured on a Release player on December 6, 2026; earlier versions of this README used a Development Player. The four update panels include rendering. MeatMotion used its position batch for the Transform tests. Among the libraries measured in each row, it was the fastest in all 31 update rows and in both creation rows; some rows measure only MeatMotion and LitMotion. [Full results and per-launch float timings](docs/pages/en/benchmark.md)

At a smaller scale, a separate Unity 6.3 test moved 16 independent Transforms. A manual update took 0.34 µs with MeatMotion and 0.96 µs with LitMotion. If your UI runs a handful of tweens, that difference alone is a weak reason to migrate.

### Against LitMotion with the same API

A separate audit runs both libraries with the same public API and setters in the same Release player, on Mono, IL2CPP and CoreCLR (one machine, Unity 6000.7). In Unity's player loop MeatMotion's frame was shorter in all but two rows: for example 0.30–0.48× LitMotion's for 32,000 looping sequences and 0.61–0.80× for 64,000 Color tweens with delays, loops and cancels. It was slower for 64,000 Vector3 tweens that end and are recreated on IL2CPP (1.07×) and that loop with delays on CoreCLR (1.03×). MeatMotion builds its pages in the first update after creation, which takes 1.1–5.2× LitMotion's at 64,000 tweens; creation and the first update together are shorter in most rows but 1.05–1.58× for 64,000 Vector3 and Color tweens. Value tweens hold 1.3–2.0× the managed memory. [Method, every row and how to rerun it](benchmarks/Audit/README.md)

### How it compares

| | MeatMotion | LitMotion 2.0.2 | DOTween | PrimeTween |
| --- | --- | --- | --- | --- |
| Burst job update path | Yes | Yes | No | No |
| Managed source, no DLL | Yes | Yes | No | Yes |
| Seek a whole sequence from one handle | Yes | Yes | Partial | Yes |
| LitMotion 2.0.2 API | Mostly; [differences](docs/pages/en/migration.md) | — | No | No |
| 64,000 float tweens, median frame | **1.727 ms** | 2.292 ms | 5.891 ms | 9.260 ms |

MeatMotion requires Unity 6.3 or later. LitMotion, DOTween and PrimeTween support older editors. Numbers are from the comparison project in this repository; reproduce them with the linked harness.

## Using LitMotion today?

Rename `LMotion` to `MMotion`. Switch `using LitMotion` and `using LitMotion.Extensions` to their MeatMotion equivalents and update your assembly references. You can migrate one screen at a time. Keep each sequence, its children and their handles in the same library.

The compatibility target is LitMotion 2.0.2. Most code moves over by changing namespaces; some types are renamed, and the float factory returns a different builder type. All 149 tests ported from that version passed on Unity 6000.3.29f1. One known difference affects setters that seek another tween later in the same frame. Serialized type names in existing prefabs also need checking. [Migration guide](docs/pages/en/migration.md)

## Documentation

- [Quickstart](docs/pages/en/index.md) and [FAQ](docs/pages/en/faq.md)
- [Await and cancellation](docs/pages/en/await.md), [update phases and clocks](docs/pages/en/clocks.md)
- [Benchmark details](docs/pages/en/benchmark.md)
- [API reference](docs/README.md#api-reference) · [Hosted docs](https://meatmotion.garume.work/en/)

## Contributing

Issues and pull requests are welcome. [Open an issue](https://github.com/Garume/MeatMotion/issues) for a bug or a missing binding, and read [CONTRIBUTING.md](CONTRIBUTING.md) before sending a patch.

## Source tree

| Directory | Contents |
| --- | --- |
| [UPM package](src/MeatMotion/Assets/MeatMotion) | Runtime, Editor tools, optional integrations and the package tests |
| [Unity project](src/MeatMotion) | Runnable examples and sequence preview |
| [Comparison project](benchmarks/TweenComparison) | Test harness, dependency versions and reproduction steps |
| [Documentation](docs) | Markdown pages and static site build |

[Package architecture](docs/ARCHITECTURE.md)

## Also by Garume

- [ContextCircleMenu](https://github.com/Garume/ContextCircleMenu) — open a radial menu in the Scene view.
- [UniAquarium](https://github.com/Garume/UniAquarium) — build an aquarium in the Unity Editor.
- [Unity Redux Middleware](https://github.com/Garume/Unity-Redux-Middleware) — domain middleware for AppUI Redux.

## Acknowledgements

MeatMotion's API follows [LitMotion](https://github.com/annulusgames/LitMotion) by annulusgames, and its compatibility tests are ported from LitMotion's own tests (MIT). The comparison project builds on [annulusgames/TweenPerformance](https://github.com/annulusgames/TweenPerformance). Thanks to the LitMotion author and contributors.

The `Runtime/Bulk` directory contains a fork of LitMotion by annulusgames.
See the [included copyright notice and MIT license](src/MeatMotion/Assets/MeatMotion/Runtime/Bulk/LICENSE-LitMotion.md).

## License

[MIT](LICENSE)
