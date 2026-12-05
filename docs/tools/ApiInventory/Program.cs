using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Parse the package without loading Unity or its optional integrations.
if (args.Length != 2) throw new ArgumentException("Usage: ApiInventory <package folder> <output.json>");
var package = Path.GetFullPath(args[0]);
var assemblies = Directory.GetFiles(package, "*.asmdef", SearchOption.AllDirectories)
    .ToDictionary(path => Path.GetDirectoryName(path)!, path => JsonDocument.Parse(File.ReadAllText(path)).RootElement);
var defines = assemblies.Values.SelectMany(assembly =>
    assembly.TryGetProperty("versionDefines", out var versionDefines)
        ? versionDefines.EnumerateArray().Select(item => item.GetProperty("define").GetString()!)
        : Enumerable.Empty<string>()).Append("UNITY_EDITOR").Append("DEVELOPMENT_BUILD").Distinct();
var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: defines);
var results = new SortedDictionary<string, ApiType>(StringComparer.Ordinal);

foreach (var file in Directory.GetFiles(package, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
{
    var relative = Path.GetRelativePath(package, file).Replace('\\', '/');
    // The package's own tests are public classes, but not API.
    if (relative.StartsWith("Tests/", StringComparison.Ordinal)) continue;
    var assemblyDir = Path.GetDirectoryName(file)!;
    while (!assemblies.ContainsKey(assemblyDir)) assemblyDir = Path.GetDirectoryName(assemblyDir)!;
    var assembly = assemblies[assemblyDir].GetProperty("name").GetString()!;
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, relative);
    var errors = tree.GetDiagnostics().Where(error => error.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length != 0) throw new InvalidDataException(string.Join("\n", errors.Select(e => e.ToString())));
    var root = tree.GetRoot();
    var conditions = new Conditions(root);

    foreach (var decl in root.DescendantNodes().OfType<MemberDeclarationSyntax>())
    {
        if (decl is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)) continue;
        if (!IsPublic(decl) || decl.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any(parent => !IsPublic(parent))) continue;
        var ns = string.Join(".", decl.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name));
        var hierarchy = decl.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Cast<MemberDeclarationSyntax>().Append(decl);
        var id = ns + "." + string.Join(".", hierarchy.Select(n => Name(n) + Arity(n)));
        var display = string.Join(".", hierarchy.Select(n => Name(n) + TypeArgs(n)));
        var keyword = decl switch {
            TypeDeclarationSyntax t => t.Keyword.Text,
            EnumDeclarationSyntax => "enum",
            DelegateDeclarationSyntax => "delegate",
            _ => throw new InvalidOperationException()
        };
        if (!results.TryGetValue(id, out var item))
            results[id] = item = new ApiType(id, display, ns, assembly, keyword);
        var signature = decl switch {
            BaseTypeDeclarationSyntax t => Prefix(decl, t.OpenBraceToken.SpanStart),
            _ => Clean(decl.WithoutLeadingTrivia().ToString()).TrimEnd(';')
        };
        var loc = Location(decl, relative, conditions);
        item.Declarations.Add(new(signature, loc));
        if (decl is EnumDeclarationSyntax enumeration)
        {
            foreach (var value in enumeration.Members)
                item.Members.Add(new(value.Identifier.Text, "value", Clean(value.ToString()), Location(value, relative, conditions)));
        }
        if (decl is not TypeDeclarationSyntax type) continue;
        foreach (var member in type.Members)
        {
            if (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax || !IsPublic(member)) continue;
            var source = Location(member, relative, conditions);
            switch (member)
            {
                case FieldDeclarationSyntax field:
                    foreach (var variable in field.Declaration.Variables)
                    {
                        var fieldHead = Prefix(field, field.Declaration.Variables.First().SpanStart);
                        var value = field.Modifiers.Any(SyntaxKind.ConstKeyword) ? variable.ToString() : variable.Identifier.Text;
                        item.Members.Add(new(variable.Identifier.Text, "field", fieldHead + " " + Clean(value) + ";", source));
                    }
                    break;
                case BaseMethodDeclarationSyntax method:
                    var end = method.Body?.SpanStart ?? method.ExpressionBody?.SpanStart ?? method.SemicolonToken.SpanStart;
                    if (method is ConstructorDeclarationSyntax { Initializer: not null } ctor) end = ctor.Initializer.SpanStart;
                    var methodName = method switch {
                        MethodDeclarationSyntax m => m.Identifier.Text,
                        ConstructorDeclarationSyntax c => c.Identifier.Text,
                        OperatorDeclarationSyntax o => "operator " + o.OperatorToken.Text,
                        ConversionOperatorDeclarationSyntax c => c.ImplicitOrExplicitKeyword.Text + " operator " + c.Type,
                        _ => throw new NotSupportedException(method.Kind().ToString())
                    };
                    var returns = method switch {
                        MethodDeclarationSyntax m => m.ReturnType.ToString(),
                        OperatorDeclarationSyntax op => op.ReturnType.ToString(),
                        ConversionOperatorDeclarationSyntax op => op.Type.ToString(),
                        _ => null
                    };
                    item.Members.Add(new(methodName, method is ConstructorDeclarationSyntax ? "constructor" : "method", Prefix(method, end), source,
                        method.ParameterList.Parameters.Select(p => new Argument(p.Identifier.Text, p.Type?.ToString() ?? "",
                            p.Modifiers.ToString(), p.Default?.Value.ToString())).ToArray(), returns));
                    break;
                case BasePropertyDeclarationSyntax prop:
                    var arrow = prop switch {
                        PropertyDeclarationSyntax p => p.ExpressionBody,
                        IndexerDeclarationSyntax i => i.ExpressionBody,
                        _ => null
                    };
                    var propName = prop is PropertyDeclarationSyntax p2 ? p2.Identifier.Text : "this";
                    var access = prop.AccessorList?.Accessors.Where(a => a.Modifiers.Count == 0 || a.Modifiers.Any(SyntaxKind.PublicKeyword))
                        .Select(a => a.Keyword.Text + ";") ?? new[] { "get;" };
                    var head = Prefix(prop, prop.AccessorList?.SpanStart ?? arrow!.SpanStart);
                    item.Members.Add(new(propName, "property", head + " { " + string.Join(" ", access) + " }", source));
                    break;
                default:
                    throw new NotSupportedException($"Unhandled public member {member.Kind()} at {relative}:{source.Line}");
            }
        }
    }
}

var json = JsonSerializer.Serialize(results.Values, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
File.WriteAllText(args[1], json);

static bool IsPublic(MemberDeclarationSyntax node) =>
    node.Modifiers.Any(SyntaxKind.PublicKeyword) ||
    node.Parent is InterfaceDeclarationSyntax && !node.Modifiers.Any(m => m.IsKind(SyntaxKind.PrivateKeyword)
        || m.IsKind(SyntaxKind.ProtectedKeyword) || m.IsKind(SyntaxKind.InternalKeyword));

static string Name(MemberDeclarationSyntax node) => node is BaseTypeDeclarationSyntax t ? t.Identifier.Text : ((DelegateDeclarationSyntax)node).Identifier.Text;
static TypeParameterListSyntax? Parameters(MemberDeclarationSyntax node) => node switch {
    TypeDeclarationSyntax t => t.TypeParameterList,
    DelegateDeclarationSyntax d => d.TypeParameterList,
    _ => null
};
static string Arity(MemberDeclarationSyntax node) => Parameters(node) is { } p ? "`" + p.Parameters.Count : "";
static string TypeArgs(MemberDeclarationSyntax node) => Parameters(node)?.ToString() ?? "";
static string Clean(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
static string Prefix(MemberDeclarationSyntax node, int end)
{
    var first = node.AttributeLists.LastOrDefault()?.GetLastToken().GetNextToken() ?? node.GetFirstToken();
    return Clean(node.SyntaxTree.GetText().ToString(Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(first.SpanStart, end)));
}
static Source Location(SyntaxNode node, string path, Conditions conditions) =>
    new(path, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, conditions.At(node.SpanStart));

record Source(string Path, int Line, string Condition);
record Declaration(string Signature, Source Source);
record Argument(string Name, string Type, string Modifiers, string? Default);
record Member(string Name, string Kind, string Signature, Source Source, Argument[]? Parameters = null, string? Returns = null);
record ApiType(string Id, string Display, string Namespace, string Assembly, string Kind)
{
    public List<Declaration> Declarations { get; } = new();
    public List<Member> Members { get; } = new();
}

sealed class Conditions
{
    private readonly List<(int Position, string Condition)> changes = new();

    public Conditions(SyntaxNode root)
    {
        var stack = new Stack<(string Active, string Prior)>();
        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            switch (trivia.GetStructure())
            {
                case IfDirectiveTriviaSyntax d: stack.Push((d.Condition.ToString(), d.Condition.ToString())); break;
                case ElseDirectiveTriviaSyntax:
                    var previous = stack.Pop().Prior;
                    stack.Push(("!(" + previous + ")", previous));
                    break;
                case EndIfDirectiveTriviaSyntax: stack.Pop(); break;
                case ElifDirectiveTriviaSyntax d:
                    var prior = stack.Pop().Prior;
                    stack.Push(($"!({prior}) && ({d.Condition})", $"({prior}) || ({d.Condition})"));
                    break;
                default: continue;
            }
            changes.Add((trivia.Span.End, string.Join(" && ", stack.Reverse().Select(item => item.Active))));
        }
    }

    public string At(int position) => changes.LastOrDefault(change => change.Position <= position).Condition ?? "";
}
