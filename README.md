# <img src="docs/assets/mark.webp" alt="" height="44"> MeatMotion

**Fast, seekable tweens for Unity, with a LitMotion-compatible API.**

v0.1.0 · [MIT License](LICENSE) · English · [日本語](README_JA.md) · [API reference](docs/README.md#api-reference) · [Migration from LitMotion](docs/pages/en/migration.md) · [Benchmarks](benchmarks/TweenComparison/README.md)

<img src="docs/assets/sequence-seek.gif" alt="A sequence of a move, a fade and a scale is played once, then scrubbed back and forth by setting sequence.Time on its single handle. A timeline shows the Append, Join and Insert intervals and the current time." width="100%">

MeatMotion is a tween library for Unity 6.3 and later. Combine a menu slide and fade into one sequence, then set the parent handle’s `Time` to preview any point in the animation. The runtime is implemented independently of LitMotion.

## Move a cube

1. In Unity's Package Manager, choose **+ → Install package from git URL** and enter `https://github.com/Garume/MeatMotion.git?path=src/MeatMotion/Assets/MeatMotion`. From a local clone, **Install package from disk** with `src/MeatMotion/Assets/MeatMotion/package.json` works as well.
2. Save the script below as `MoveCube.cs`, attach it to a Cube, and press Play. Its local X position moves from 0 to 5 in 0.4 seconds.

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

## Performance

With 64,000 distinct float properties animating, median frame time was **1.727 ms** with MeatMotion and **2.292 ms** with LitMotion 2.0.2. Creating and binding all 64,000 tweens took 4.946 and 11.565 ms respectively.

<picture>
  <source media="(max-width: 640px)" srcset="docs/assets/tween-benchmarks-mobile.png">
  <img src="docs/assets/tween-benchmarks.png" alt="Whole-frame and batch creation times for seven Unity tween libraries. The linked benchmark page lists every value." width="100%">
</picture>

Three launches of a Unity 6000.6.5f1 Windows x64 Mono Release Player. These numbers were re-measured on a Release player on December 6, 2026; earlier versions of this README used a Development Player. The four update panels include rendering. MeatMotion used its position batch for the Transform tests. It was the fastest in all 31 update workloads and in both creation workloads. [Full results and per-launch float timings](docs/pages/en/benchmark.md)

At a smaller scale, a separate Unity 6.3 test moved 16 independent Transforms. A manual update took 0.34 µs with MeatMotion and 0.96 µs with LitMotion. If your UI runs a handful of tweens, that difference alone is a weak reason to migrate.

## Using LitMotion today?

Rename `LMotion` to `MMotion`. Switch `using LitMotion` and `using LitMotion.Extensions` to their MeatMotion equivalents and update your assembly references. You can migrate one screen at a time. Keep each sequence, its children and their handles in the same library.

The compatibility target is LitMotion 2.0.2. Most code moves over by changing namespaces; some types are renamed, and the float factory returns a different builder type. All 149 tests ported from that version passed on Unity 6000.3.29f1. One known difference affects setters that seek another tween later in the same frame. Serialized type names in existing prefabs also need checking. [Migration guide](docs/pages/en/migration.md)

## Source tree

| Directory | Contents |
| --- | --- |
| [UPM package](src/MeatMotion/Assets/MeatMotion) | Runtime, Editor tools, optional integrations and the package tests |
| [Unity project](src/MeatMotion) | Runnable examples and sequence preview |
| [Comparison project](benchmarks/TweenComparison) | Test harness, dependency versions and reproduction steps |
| [Documentation](docs) | Markdown pages and static site build |

[Package architecture](docs/ARCHITECTURE.md)
