using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Isotope.Generator;

/// <summary>
/// Writes <c>IsotopeBuild.Declare()</c> for every class with <c>[Target]</c> methods. A class it cannot
/// read (bad shape, unknown target, cycle, ...) gets nothing, and the compiler reports CS0534 for it.
/// </summary>
[Generator]
public sealed class BuildGenerator : IIncrementalGenerator
{
    // As `global::Isotope.Cmd`, with the `?` of a nullable reference: `Cmd?` is not a target's return type.
    static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Without `global::` and without escaping: the parts are escaped one by one where they are written.
    static readonly SymbolDisplayFormat Plain = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Only plain values travel from here on, never symbols: editing the body of a target gives an
        // equal TargetMethod, so nothing after this step runs again while the user types.
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Isotope.TargetAttribute",
            static (_, _) => true,
            static (found, _) => found.TargetSymbol is IMethodSymbol method ? Read(method, found.TargetNode) : null)
            .Where(static target => target is not null)
            .Select(static (target, _) => target!);

        context.RegisterSourceOutput(methods.Collect(), static (output, all) =>
        {
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var targets in all.GroupBy(target => (target.Namespace, target.Class)))
            {
                if (Order([.. targets]) is not { } ordered)
                    continue;

                var (ns, name) = targets.Key;
                var file = new string([.. $"{ns}.{name}".TrimStart('.').Select(c => char.IsLetterOrDigit(c) || c == '.' ? c : '_')]);
                // File names ignore case, class names do not; a name taken twice would throw.
                while (!files.Add(file))
                    file += "_";
                output.AddSource(file + ".g.cs", Write(ns, name, ordered));
            }
        });
    }

    // Null when the type cannot be a build class: its methods must not be mixed with those of a build
    // class of the same short name.
    static TargetMethod? Read(IMethodSymbol method, SyntaxNode syntax)
    {
        var type = method.ContainingType;
        if (!IsBuildClass(type, syntax))
            return null;

        var ns = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(Plain);
        var after = After(method);
        // [Target] also compiles on an accessor, an operator, a local function or a lambda.
        var call = syntax is MethodDeclarationSyntax && after is not null ? Call(method) : null;
        return new TargetMethod(ns, type.Name, method.Name, call, after ?? []);
    }

    // What the generated half can extend: nothing can be added to a class that is not partial, and
    // nested, generic, abstract and file-local classes are not supported.
    static bool IsBuildClass(INamedTypeSymbol type, SyntaxNode syntax) =>
        syntax.FirstAncestorOrSelf<TypeDeclarationSyntax>() is ClassDeclarationSyntax declaration
        && declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
        && type is { ContainingType: null, IsGenericType: false, IsAbstract: false, IsFileLocal: false }
        && type.BaseType?.ToDisplayString(Plain) == "Isotope.IsotopeBuild";

    // The names in [After(...)], none without it, or null when one is not a string. Read while the user
    // types, so any argument may be missing or wrong.
    static ImmutableArray<string>? After(IMethodSymbol method)
    {
        var attribute = method.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString(Plain) == "Isotope.AfterAttribute");
        if (attribute is null)
            return ImmutableArray<string>.Empty;
        if (attribute.ConstructorArguments is not { Length: 1 } arguments || arguments[0] is not { Kind: TypedConstantKind.Array, IsNull: false })
            return null;

        var names = arguments[0].Values.Select(value => value.Kind == TypedConstantKind.Primitive ? value.Value as string : null).ToList();
        return names.Contains(null) ? null : [.. names.Distinct().Select(name => name!)];
    }

    // The Task<Step> expression of the target's lambda, or null when the method has a wrong shape.
    static string? Call(IMethodSymbol method)
    {
        if (method is not { MethodKind: MethodKind.Ordinary, IsGenericMethod: false, RefKind: RefKind.None })
            return null;

        if (method.Parameters.Length > 1
            || method.Parameters.Any(p => p.RefKind != RefKind.None || p.Type.ToDisplayString(Qualified) != "global::System.Threading.CancellationToken"))
        {
            return null;
        }

        // Through `this` or the class, so a target named `ct` or `t0` is not taken for the generated names.
        var owner = method.IsStatic ? method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : "this";
        var call = $"{owner}.@{method.Name}({(method.Parameters.Length == 0 ? "" : "ct")})";
        return method.ReturnType.ToDisplayString(Qualified) switch
        {
            "global::Isotope.Cmd" or "global::Isotope.Cmd[]" => $"global::Isotope.Sh.Run({call}, ct)",
            "global::Isotope.Step" => $"global::System.Threading.Tasks.Task.FromResult<global::Isotope.Step>({call})",
            "global::System.Threading.Tasks.Task<global::Isotope.Step>" => call,
            _ => null,
        };
    }

    // Declaration order, dependencies first, or null when the class cannot be written: a method with a
    // wrong shape, two with one name, a name no target has, or a cycle.
    static List<TargetMethod>? Order(List<TargetMethod> targets)
    {
        if (targets.Any(target => target.Call is null)
            || targets.Select(target => Kebab.From(target.Name)).Distinct().Count() != targets.Count)
        {
            return null;
        }

        // ponytail: quadratic, fine for the tens of targets a build has
        var ordered = new List<TargetMethod>();
        var done = new HashSet<string>();
        while (targets.Count > 0)
        {
            var next = targets.FindIndex(target => target.After.All(done.Contains));
            if (next < 0)
                return null;

            ordered.Add(targets[next]);
            done.Add(targets[next].Name);
            targets.RemoveAt(next);
        }

        return ordered;
    }

    static string Write(string ns, string name, List<TargetMethod> targets)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n#pragma warning disable\n\n");
        // `@` before every user name: any of them may be a keyword.
        if (ns.Length > 0)
            source.Append("namespace @").Append(ns.Replace(".", ".@")).Append(";\n\n");
        // Sealed: a class deriving from a build class would keep the list written here, without its own targets.
        source.Append("sealed partial class @").Append(name).Append("\n{\n")
            .Append("    protected override global::System.Collections.Generic.IReadOnlyList<global::Isotope.Target> Declare()\n    {\n");

        for (var i = 0; i < targets.Count; i++)
        {
            source.Append($"        var t{i} = new global::Isotope.Target({SymbolDisplay.FormatLiteral(Kebab.From(targets[i].Name), quote: true)}, ct => {targets[i].Call}");
            foreach (var dependency in targets[i].After)
                source.Append($", t{targets.FindIndex(target => target.Name == dependency)}");
            source.Append(");\n");
        }

        return source
            .Append("        return [").Append(string.Join(", ", targets.Select((_, i) => $"t{i}"))).Append("];\n    }\n}\n")
            .ToString();
    }

    // Call is null when the method cannot be a target. ImmutableArray compares by reference, so the
    // equality the pipeline caches on is written out.
    sealed class TargetMethod(string ns, string type, string name, string? call, ImmutableArray<string> after) : IEquatable<TargetMethod>
    {
        public string Namespace => ns;
        public string Class => type;
        public string Name => name;
        public string? Call => call;
        public ImmutableArray<string> After => after;

        public bool Equals(TargetMethod? other) =>
            other is not null
            && (Namespace, Class, Name, Call) == (other.Namespace, other.Class, other.Name, other.Call)
            && After.SequenceEqual(other.After);

        public override bool Equals(object? obj) => Equals(obj as TargetMethod);

        public override int GetHashCode() => (Namespace, Class, Name, Call, After.Length).GetHashCode();
    }
}
