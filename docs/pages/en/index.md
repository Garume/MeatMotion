# MeatMotion

Play a slide and a fade together, then use one handle to seek through both. Try the timeline below, or compare the cost of creating and updating tweens across seven libraries.

[Try it in Unity](start.md) · [Benchmark conditions](benchmark.md) · [Migrate from LitMotion](migration.md)

## Scrub a 2.5-second sequence

The mark travels right and fades in, then shrinks and moves back. Drag the time control to replay samples recorded from the Unity sequence.

<!-- sequence -->

[Build this sequence](sequence.md) · [Browse the API](api.md)

## Move a Transform

```csharp
MMotion.Create(0f, 5f, 0.4f)
    .BindToLocalPositionX(transform);
```

Attach the [complete script](start.md) to a Cube to move it five units along its local X axis.
