# <img src="docs/assets/mark.webp" alt="" height="44"> MeatMotion

> [!CAUTION]
> **Apology: MeatMotion contains benchmark hacks: it was tuned for the benchmark figures and is not optimized for real use cases. This was our mistake, and we are sorry.**
>
> **Please do not use MeatMotion. The benchmark figures in this repository and on the site, and every claim that it is faster than LitMotion or other libraries, cannot be relied on.**

**Seekable tweens for Unity, with a LitMotion-compatible API.**

[![OpenUPM version](https://img.shields.io/openupm/v/com.garume.meat-motion?label=openupm&color=blue)](https://openupm.com/packages/com.garume.meat-motion/)
[![OpenUPM downloads](https://img.shields.io/openupm/dm/com.garume.meat-motion?label=downloads)](https://openupm.com/packages/com.garume.meat-motion/)
[![GitHub stars](https://img.shields.io/github/stars/Garume/MeatMotion?style=flat)](https://github.com/Garume/MeatMotion/stargazers)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Unity](https://img.shields.io/badge/Unity-6.3%2B-000)
[![docs](https://img.shields.io/badge/docs-meatmotion.garume.work-341e2a)](https://meatmotion.garume.work)

v0.2.0 · [MIT License](LICENSE) · English · [日本語](README_JA.md) · [API reference](docs/README.md#api-reference) · [Migration from LitMotion](docs/pages/en/migration.md) · [Benchmarks](benchmarks/TweenComparison/README.md)

<img src="docs/assets/sequence-seek.gif" alt="A sequence of a move, a fade and a scale is played once, then scrubbed back and forth by setting sequence.Time on its single handle. A timeline shows the Append, Join and Insert intervals and the current time." width="100%">

MeatMotion is a tween library for Unity 6.3 and later. Combine a menu slide and fade into one sequence, then set the parent handle’s `Time` to preview any point in the animation. The runtime is implemented independently of LitMotion.

> **If MeatMotion saves you time, [★ star the repository](https://github.com/Garume/MeatMotion).** Stars help other Unity developers find the project and are the main signal that it is worth maintaining.

## Why MeatMotion

- **One handle owns the whole timeline.** `Append`, `Join` and `Insert` build a sequence; setting `sequence.Time` seeks every child at once, forwards or backwards. That makes scrubbing, recording and replaying UI motion straightforward.
- **Burst jobs.** The update path runs in Burst jobs over native storage.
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

With 64,000 distinct float properties animating, median frame time was **1.727 ms** with MeatMotion and **2.292 ms** with LitMotion 2.0.2. Creating and binding all 64,000 tweens took 4.946 and 11.565 ms respectively.

<picture>
  <source media="(max-width: 640px)" srcset="docs/assets/tween-benchmarks-mobile.png">
  <img src="docs/assets/tween-benchmarks.png" alt="Whole-frame and batch creation times for seven Unity tween libraries. The linked benchmark page lists every value." width="100%">
</picture>

Three launches of a Unity 6000.6.5f1 Windows x64 Mono Release Player. These numbers were re-measured on a Release player on December 6, 2026; earlier versions of this README used a Development Player. The four update panels include rendering. MeatMotion used its position batch for the Transform tests. It was the fastest in all 31 update workloads and in both creation workloads. [Full results and per-launch float timings](docs/pages/en/benchmark.md)

At a smaller scale, a separate Unity 6.3 test moved 16 independent Transforms. A manual update took 0.34 µs with MeatMotion and 0.96 µs with LitMotion. If your UI runs a handful of tweens, that difference alone is a weak reason to migrate.

### How it compares

| | MeatMotion | LitMotion 2.0.2 | DOTween | PrimeTween |
| --- | --- | --- | --- | --- |
| Burst job update path | Yes | Yes | No | No |
| Managed source, no DLL | Yes | Yes | No | Yes |
| Seek a whole sequence from one handle | Yes | Yes | Partial | Yes |
| LitMotion API drop-in | Yes | — | No | No |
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

## License

[MIT](LICENSE)

[![Star History Chart](https://api.star-history.com/svg?repos=Garume/MeatMotion&type=Date)](https://star-history.com/#Garume/MeatMotion&Date)
