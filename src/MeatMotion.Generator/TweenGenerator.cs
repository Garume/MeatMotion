using System;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace MeatMotion.Generator
{
    [Generator(LanguageNames.CSharp)]
    public sealed class TweenGenerator : IIncrementalGenerator
    {
        const string AttributeName = "MeatMotion.Bulk.GenerateTweenAttribute";
        const string Bulk = "global::MeatMotion.Bulk.";

        static readonly DiagnosticDescriptor InvalidDeclaration = Error("MMT001",
            "Invalid tween declaration", "Declare '{0}' as a top-level, non-generic partial struct. The names Play and GeneratedWriter are reserved");

        static readonly DiagnosticDescriptor InvalidMember = Error("MMT002",
            "Tween target must be writable", "'{0}' must name an accessible, writable instance field or property of a class");

        static readonly DiagnosticDescriptor InvalidValue = Error("MMT003",
            "Unsupported tween value", "Cannot animate '{0}'. Use float, double, int, long, Vector2, Vector3, Vector4, Quaternion, Color or Rect");

        static DiagnosticDescriptor Error(string id, string title, string message)
            => new DiagnosticDescriptor(id, title, message, "MeatMotion", DiagnosticSeverity.Error, true);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            // Roslyn 4.3's attribute-name filter can miss an alias imported in an
            // enclosing namespace. Resolve the symbol only for attributed structs.
            var bindings = context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax { AttributeLists.Count: > 0 }
                    && (node is StructDeclarationSyntax || node is RecordDeclarationSyntax),
                static (ctx, token) => Generate(ctx, token))
                .Where(static result => result.HasValue)
                .Select(static (result, _) => result.GetValueOrDefault());

            context.RegisterSourceOutput(bindings, static (ctx, result) =>
            {
                if (result.Error != null) ctx.ReportDiagnostic(result.Error);
                else ctx.AddSource(result.Name, SourceText.From(result.Code, Encoding.UTF8));
            });
        }

        readonly struct Result
        {
            public readonly Diagnostic? Error;
            public readonly string Name;
            public readonly string Code;

            public Result(string name, string code)
            {
                Error = null;
                Name = name;
                Code = code;
            }

            public Result(Diagnostic error)
            {
                Error = error;
                Name = Code = string.Empty;
            }
        }

        static Result? Generate(GeneratorSyntaxContext ctx, CancellationToken token)
        {
            var node = (TypeDeclarationSyntax)ctx.Node;
            if (ctx.SemanticModel.GetDeclaredSymbol(node, token) is not INamedTypeSymbol marker)
                return null;
            var attribute = marker.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == AttributeName);
            // The same symbol can be visited for multiple partial declarations.
            var source = attribute?.ApplicationSyntaxReference;
            if (source == null || source.SyntaxTree != node.SyntaxTree || !node.Span.Contains(source.Span))
                return null;

            var location = node.Identifier.GetLocation();
            if (node is not StructDeclarationSyntax declaration ||
                !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) || marker.Arity != 0 ||
                marker.ContainingType != null || marker.IsRefLikeType || marker.Name is "Play" or "GeneratedWriter" ||
                marker.GetMembers("Play").Length != 0 || marker.GetMembers("GeneratedWriter").Length != 0)
            {
                return new Result(Diagnostic.Create(InvalidDeclaration, location, marker.Name));
            }

            var args = attribute!.ConstructorArguments;
            var member = args.Length == 2 ? args[1].Value as string : null;
            if (args.Length != 2 || args[0].Value is not INamedTypeSymbol target ||
                target.TypeKind != TypeKind.Class || target.IsUnboundGenericType ||
                string.IsNullOrEmpty(member) || !IsName(member!) ||
                !ctx.SemanticModel.Compilation.IsSymbolAccessibleWithin(target, marker) ||
                (marker.DeclaredAccessibility == Accessibility.Public && !IsPublic(target)) ||
                WritableType(ctx.SemanticModel.Compilation, marker, target, member!) is not ITypeSymbol value)
            {
                return new Result(Diagnostic.Create(InvalidMember, location, member ?? string.Empty));
            }

            var adapter = Adapter(value);
            if (adapter == null)
                return new Result(Diagnostic.Create(InvalidValue, location, value.ToDisplayString()));

            var ns = marker.ContainingNamespace;
            var scope = ns.IsGlobalNamespace ? string.Empty : ns.ToDisplayString();
            var code = Emit(scope, marker.Name, marker.IsReadOnly,
                target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), member!,
                value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), adapter);
            return new Result(HintName(marker), code);
        }

        static string HintName(INamedTypeSymbol marker)
        {
            // Hint names are case-insensitive and cannot contain the C# @ escape.
            // Reserve '-' for upper-case letters and escaping combining marks.
            var name = new StringBuilder();
            foreach (char c in marker.ToDisplayString())
            {
                if (c == '@') continue;
                if (char.IsUpper(c)) name.Append('-');
                if (char.IsLetterOrDigit(c) || c == '.' || c == '_') name.Append(c);
                else name.Append("--").Append(((int)c).ToString("x4"));
            }
            return name.Append(".Tween.g.cs").ToString();
        }

        static bool IsName(string name) =>
            SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None;

        static bool IsPublic(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array) return IsPublic(array.ElementType);
            if (type is not INamedTypeSymbol named) return false;
            for (INamedTypeSymbol? t = named; t != null; t = t.ContainingType)
            {
                if (t.DeclaredAccessibility != Accessibility.Public || !t.TypeArguments.All(IsPublic)) return false;
            }
            return true;
        }

        static ITypeSymbol? WritableType(Compilation compilation, INamedTypeSymbol marker,
            INamedTypeSymbol target, string name)
        {
            for (INamedTypeSymbol? t = target; t != null; t = t.BaseType)
            {
                var members = t.GetMembers(name);
                if (members.Length == 0) continue;
                if (members.Length != 1 || members[0].IsStatic) return null;
                switch (members[0])
                {
                    case IFieldSymbol f when !f.IsConst && !f.IsReadOnly &&
                        compilation.IsSymbolAccessibleWithin(f, marker, target):
                        return f.Type;
                    case IPropertySymbol p when !p.IsIndexer && p.SetMethod is { IsInitOnly: false } setter &&
                        compilation.IsSymbolAccessibleWithin(setter, marker, target):
                        return p.Type;
                    default: return null;
                }
            }
            return null;
        }

        static string? Adapter(ITypeSymbol type) => type.SpecialType switch
        {
            SpecialType.System_Single => "Float",
            SpecialType.System_Double => "Double",
            SpecialType.System_Int32 => "Int",
            SpecialType.System_Int64 => "Long",
            _ => type.ToDisplayString() switch
            {
                "UnityEngine.Vector2" or "UnityEngine.Vector3" or "UnityEngine.Vector4" or
                "UnityEngine.Quaternion" or "UnityEngine.Color" or "UnityEngine.Rect" => type.Name,
                _ => null
            }
        };

        static string Emit(string scope, string name, bool readOnly, string target,
            string member, string value, string adapter)
        {
            string options = adapter == "Int" || adapter == "Long" ? "IntegerOptions" : "NoOptions";
            var sb = new StringBuilder();
            sb.AppendLine("// <auto-generated/>");
            if (scope.Length > 0) sb.Append("namespace ").Append(scope).AppendLine(" {");
            if (readOnly) sb.Append("readonly ");
            sb.AppendLine($@"partial struct @{name}
{{
    private readonly struct GeneratedWriter : {Bulk}ITweenWriter<{target}, {value}>
    {{
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Write({target} target, {value} value) => target.@{member} = value;
    }}

    public static {Bulk}MotionHandle Play({target} target, {value} from, {value} to,
        float duration, {Bulk}Ease ease = {Bulk}Ease.Linear, global::System.Action onComplete = null)
        => Play(target, from, to, new {Bulk}TweenTiming(duration, ease), onComplete: onComplete);

    public static {Bulk}MotionHandle Play({target} target, {value} from, {value} to,
        in {Bulk}TweenTiming timing, {Bulk}IMotionScheduler scheduler = null, global::System.Action onComplete = null)
        => {Bulk}GeneratedTween.Play<{target}, {value}, {Bulk}{options},
            {Bulk}Adapters.{adapter}MotionAdapter, GeneratedWriter>(target, from, to, in timing, scheduler, onComplete);
}}");
            if (scope.Length > 0) sb.AppendLine("}");
            return sb.ToString();
        }
    }
}
