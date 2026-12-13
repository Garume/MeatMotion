# MeatMotion.Generator

This Roslyn incremental source generator is optional for consumers.
Unity loads the bundled analyzer at compile time.
See [the package guide](../MeatMotion/Assets/MeatMotion/BULK.md) for a complete declaration and two calls.

## Rebuild

Run from this directory in PowerShell with a .NET SDK and the .NET 8 runtime.
The checked-in assembly was built on Windows using SDK 10.0.101 and a CRLF checkout.

```powershell
.\build.ps1
dotnet run --project Tests/GeneratorTests.csproj --configuration Release
.\build.ps1 -Verify
```

The first command builds in Release mode and copies only `MeatMotion.Generator.dll` into
[Runtime/Bulk/Generators](../MeatMotion/Assets/MeatMotion/Runtime/Bulk/Generators).
Use `-Verify` alone to rebuild and compare SHA-256 with the bundled assembly without replacing it.
Pass `-NoRestore` after restoring the project to skip package restore.
The generator targets .NET Standard 2.0 and references Microsoft.CodeAnalysis.CSharp 4.3.1.
Unity supplies Roslyn. Keep the `RoslynAnalyzer` label and disabled platform settings in the DLL importer.
See [Unity's compiler extension instructions](https://docs.unity3d.com/6000.3/Documentation/Manual/create-source-generator.html).

## How it works

`GenerateTween` takes a class and one member name. Use `nameof` so renames are checked.
Each marked top-level partial struct gets two `Play` overloads and a private stateless writer.
The generated code assigns the target field or property directly. It does not look up the member at runtime.
The generated code lives in the assembly containing the declaration, so access rules apply there.

The runtime stores a regular binding for each handle. When an entire group shares the same writer,
it calls that writer for runs of ordinary updates. Event boundaries use the normal callback dispatch.
A different writer or an ordinary binding returns the group to individual dispatch until it empties.
A custom scheduler receives a `MotionScheduleRequest` containing both the builder and the binding.
It can adjust `request.Builder` and must forward the entire request synchronously via `inner.Schedule(ref request)`.

The console checks compile generated source against a small test API and check invalid declarations.
[GeneratedTweenTests](../MeatMotion/Assets/MeatMotion/Tests/Bulk/GeneratedTweenTests.cs) exercises the actual runtime in Unity.
[The Audit project](../../benchmarks/Audit/RUN-BULK.md) measures generated calls separately from ordinary bindings.
