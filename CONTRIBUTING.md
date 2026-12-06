# Contributing to MeatMotion

Thanks for helping. Bug reports, binding requests and documentation fixes are all useful.

## Before you start

- Search [open and closed issues](https://github.com/Garume/MeatMotion/issues?q=is%3Aissue) first.
- For a bug, include the Unity version, Burst/Collections versions, the exact code, and whether the project runs in Mono or IL2CPP. A minimal reproduction project is the fastest path to a fix.
- For a new binding, name the Unity type and property it should cover.
- For a larger change, open an issue before writing it so the design can be agreed on.

## Working on code

1. Open `src/MeatMotion` in Unity 6.3 or later.
2. Keep the public API compatible with LitMotion 2.0.2 unless the change is documented in the migration guide.
3. Follow the existing style: typed builders, extension methods in `Extensions`, no per-frame managed allocations in the update path.
4. Add or update tests under `src/MeatMotion/Assets/MeatMotion/Tests`. Run them in the Test Runner for Edit Mode and Play Mode.
5. Keep user-facing text and code comments in English. Update `README.md` and `README_JA.md` when behaviour or installation changes.

## Pull requests

- Keep each pull request to one topic.
- Describe what changed and why. Link the issue it closes.
- Note any benchmark change and the conditions you measured under.

## Commit messages

Use a short imperative subject line, for example `Keep float pages on the page path when bindings end`. The body can explain the reasoning.
