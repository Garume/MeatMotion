using MeatMotion.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// Run with dotnet run. The Unity suite exercises the emitted calls against
// the real runtime. This project also checks invalid declarations in isolation.
const string Model = """
    using System;
    using MeatMotion.Bulk;
    using Tween = MeatMotion.Bulk.GenerateTweenAttribute;

    namespace MeatMotion.Bulk
    {
        public sealed class GenerateTweenAttribute : Attribute
        {
            public GenerateTweenAttribute(Type t, string member) { }
        }
        public enum Ease { Linear }
        public readonly struct MotionHandle { }
        public readonly struct NoOptions { }
        public readonly struct IntegerOptions { }
        public interface IMotionScheduler { }
        public readonly struct TweenTiming { public TweenTiming(float duration, Ease ease) { } }
        public interface ITweenWriter<T, V> { void Write(T target, V value); }
        public static class GeneratedTween
        {
            public static MotionHandle Play<T, V, O, A, W>(T target, V from, V to,
                in TweenTiming timing, IMotionScheduler scheduler, Action onComplete)
                where W : struct, ITweenWriter<T, V> => default;
        }
        namespace Adapters
        {
            public struct FloatMotionAdapter { }
            public struct LongMotionAdapter { }
        }
    }

    public class Parent { public float Inherited { get; set; } }
    public class Target : Parent
    {
        public float Value;
        public long @event;
        public float ReadOnly { get; }
        public float PrivateSetter { get; private set; }
        public float InitOnly { get; init; }
        public static float Static;
        public readonly float Fixed;
        public string Text;
        public float this[int index] { get => 0; set { } }
    }
    """;

var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp10);
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
    .Split(Path.PathSeparator)
    .Where(path => new[] { "System.Private.CoreLib.dll", "System.Runtime.dll", "mscorlib.dll" }.Contains(Path.GetFileName(path)))
    .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
int checks = 0;
string Run(string fragment, int emitted, string? diagnostic = null)
{
    var syntax = CSharpSyntaxTree.ParseText(Model + "\n" + fragment, options);
    var input = CSharpCompilation.Create("Test", new[] { syntax }, references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    GeneratorDriver driver = CSharpGeneratorDriver.Create(
        generators: new[] { new TweenGenerator().AsSourceGenerator() }, parseOptions: options);
    driver = driver.RunGeneratorsAndUpdateCompilation(input, out var output, out var diagnostics);
    var result = driver.GetRunResult();
    if (result.GeneratedTrees.Length != emitted || result.Results.Any(r => r.Exception != null) ||
        !diagnostics.Select(d => d.Id).SequenceEqual(diagnostic == null ? Array.Empty<string>() : new[] { diagnostic }))
        throw new InvalidOperationException($"Expected {emitted} file(s), got {result.GeneratedTrees.Length}, " +
            $"expected diagnostic {diagnostic ?? "none"}\n" + fragment + "\n" +
            string.Join("\n", result.GeneratedTrees.Select(s => s.FilePath)) + "\n" +
            string.Join("\n", diagnostics.Concat(output.GetDiagnostics()).Select(d => d.ToString())));

    var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length != 0)
        throw new InvalidOperationException(fragment + "\n" + string.Join("\n", errors.Select(e => e.ToString())));
    checks++;
    return string.Join("\n", result.GeneratedTrees.Select(t => t.ToString()));
}

Run("public partial struct Empty { }", 0);
const string Valid = """
    [Tween(typeof(Target), nameof(Target.Value))]
    public readonly partial struct Fade { }
    namespace Other
    {
        [GenerateTween(typeof(Target), nameof(Target.@event))]
        internal partial struct Fade { }
        [Tween(typeof(Target), nameof(Target.Inherited))]
        internal partial struct Inherited { }
        partial struct Inherited { }
    }
    class Calls
    {
        void Use(Target t)
        {
            Fade.Play(t, 0f, 1f, 1f, onComplete: () => { });
            Other.Fade.Play(t, 0L, 1L, default(TweenTiming));
            Other.Inherited.Play(t, 0f, 1f, 2f);
        }
    }
    """;
var actual = Run(Valid, 3);
if (actual != Run(Valid, 3) || !actual.Contains("target.@event = value") ||
    !actual.Contains("MethodImplOptions.AggressiveInlining") ||
    !actual.Contains("IntegerOptions") || !actual.Contains("target.@Inherited = value"))
    throw new InvalidOperationException("Unexpected writer or unstable output.");

foreach (var declaration in new[]
{
    "struct X { }", "partial struct G<T> { }", "ref partial struct R { }",
    "partial struct Play { }", "partial struct GeneratedWriter { }",
    "partial struct WithPlay { void Play() { } }", "partial struct WithWriter { struct GeneratedWriter { } }"
})
    Run("[Tween(typeof(Target), nameof(Target.Value))] " + declaration, 0, "MMT001");
Run("class Wrapper { [Tween(typeof(Target), \"Value\")] partial struct X { } }", 0, "MMT001");
foreach (var member in new[] { "Missing", "ReadOnly", "PrivateSetter", "InitOnly", "Static", "Fixed", "Item", "Bad.Name", "" })
    Run($"[Tween(typeof(Target), \"{member}\")] partial struct A {{ }}", 0, "MMT002");
Run("[Tween(typeof(Target), nameof(Target.Text))] partial struct A { }", 0, "MMT003");
Run("[Tween(typeof(Target), null)] partial struct A { }", 0, "MMT002");
Run("[Tween(typeof(float), \"Value\")] partial struct A { }", 0, "MMT002");
Run("class Local { public float X; } [Tween(typeof(Local), \"X\")] public partial struct A { }", 0, "MMT002");
Run("class Local { } public class T<V> { public float X; } " +
    "[Tween(typeof(T<Local[]>), \"X\")] public partial struct A { }", 0, "MMT002");
Run("public class T<V> { public float X; } [Tween(typeof(T<>), \"X\")] partial struct A { }", 0, "MMT002");
Run("public class T<V> { public float X; } [Tween(typeof(T<int>), \"X\")] public partial struct A { }", 1);
Run("namespace @class { [Tween(typeof(Target), \"Value\")] partial struct @event { } }", 1);
Run("[Tween(typeof(Target), \"Value\")] partial struct Show { } " +
    "[Tween(typeof(Target), \"Value\")] partial struct show { }", 2);
Run("[Tween(typeof(Target), \"Value\")] partial struct 移動 { } " +
    "[Obsolete] partial struct 移動 { }", 1);
Console.WriteLine($"Passed {checks} generator checks.");
