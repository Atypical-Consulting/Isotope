using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Isotope.Generator;

/// <summary>
/// Writes IsotopeBuild.Declare() for every class with [Target] methods. A class with a mistake gets an empty
/// one and the errors of <see cref="Diagnostics"/>, so that the compiler does not report CS0534 too.
/// </summary>
[Generator]
public sealed class BuildGenerator : IIncrementalGenerator
{
    // As `global::Isotope.Cmd`, with the `?` of a nullable reference: `Cmd?` is not a target's return type.
    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Without `global::` and without escaping: the parts are escaped one by one where they are written.
    private static readonly SymbolDisplayFormat Plain = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private const string BaseClass = "Isotope.IsotopeBuild";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Not on a constructor: the compiler already refuses it there (CS0592).
        var targets = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Isotope.TargetAttribute",
            static (_, _) => true,
            static (found, cancel) => found.TargetSymbol is IMethodSymbol { MethodKind: not (MethodKind.Constructor or MethodKind.StaticConstructor) } method ? Read(method, found, isTarget: true, cancel) : null);

        // A method with [After] only: without this it would be left out of the build silently.
        var others = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Isotope.AfterAttribute",
            static (_, _) => true,
            static (found, cancel) => found.TargetSymbol is IMethodSymbol { MethodKind: not (MethodKind.Constructor or MethodKind.StaticConstructor) } method && Attribute(method, "Isotope.TargetAttribute") is null
                ? Read(method, found, isTarget: false, cancel)
                : null);

        // The same for [RunsAfter] only; a method with both is read once, through [After].
        var waiting = context.SyntaxProvider.ForAttributeWithMetadataName(
            "Isotope.RunsAfterAttribute",
            static (_, _) => true,
            static (found, cancel) => found.TargetSymbol is IMethodSymbol { MethodKind: not (MethodKind.Constructor or MethodKind.StaticConstructor) } method
                && Attribute(method, "Isotope.TargetAttribute") is null && Attribute(method, "Isotope.AfterAttribute") is null
                ? Read(method, found, isTarget: false, cancel)
                : null);

        // Places move while the user types in a method above, so this step runs again; its outputs hold a
        // place only when there is a mistake, so they stay equal and nothing after it runs.
        var classes = targets.Collect().Combine(others.Collect()).Combine(waiting.Collect())
            .SelectMany(static (found, _) => Check([.. found.Left.Left.Concat(found.Left.Right).Concat(found.Right).OfType<Method>()]))
            .WithTrackingName("Classes");

        context.RegisterSourceOutput(classes, static (context, output) =>
        {
            foreach (var problem in output.Problems.Items)
            {
                context.ReportDiagnostic(Diagnostic.Create(problem.Rule, problem.Place.ToLocation(), problem.Message));
            }

            if (output.Source is not null)
            {
                context.AddSource(output.File, output.Source);
            }
        });
    }

    private static Method Read(IMethodSymbol method, GeneratorAttributeSyntaxContext found, bool isTarget, CancellationToken cancel)
    {
        var problems = ImmutableArray.CreateBuilder<Problem>();
        var type = ReadClass(found.TargetNode, found.SemanticModel, cancel);

        // Both attributes also compile on an accessor, an operator, a local function or a lambda.
        if (found.TargetNode is not MethodDeclarationSyntax declaration)
        {
            SyntaxNodeOrToken where = found.TargetNode is LocalFunctionStatementSyntax function
                ? function.Identifier
                : found.Attributes[0].ApplicationSyntaxReference!.GetSyntax(cancel);
            var shown = isTarget ? "Target" : Attribute(method, "Isotope.AfterAttribute") is null ? "RunsAfter" : "After";
            problems.Add(new(Diagnostics.WrongMethod, Place.Of(where), $"[{shown}] cannot be used here; write the target as a method of the build class"));
            return new Method(type, null, Place.Of(where), isTarget, null, default, new(problems.ToImmutable()), Refused: false);
        }

        var place = Place.Of(declaration.Identifier);
        var after = ImmutableArray.CreateBuilder<Dependency>();
        var refused = false;
        string? call = null;
        if (isTarget)
        {
            call = Call(method, place, problems, ref refused);
        }
        else
        {
            var shown = Attribute(method, "Isotope.AfterAttribute") is null ? "RunsAfter" : "After";
            problems.Add(new(Diagnostics.WrongMethod, place, $"'{method.Name}' has [{shown}] but is not a target; add [Target], or remove [{shown}]"));
        }

        if (Attribute(method, "Isotope.AfterAttribute") is { } attribute)
        {
            ReadAfter(attribute, orderOnly: false, method, found.SemanticModel, after, problems, ref refused, cancel);
        }

        if (Attribute(method, "Isotope.RunsAfterAttribute") is { } runsAfter)
        {
            ReadAfter(runsAfter, orderOnly: true, method, found.SemanticModel, after, problems, ref refused, cancel);
        }

        return new Method(type, method.MethodKind == MethodKind.Ordinary ? method.Name : null, place, isTarget, call, new(after.ToImmutable()), new(problems.ToImmutable()), refused);
    }

    private static AttributeData? Attribute(IMethodSymbol method, string name) =>
        method.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString(Plain) == name);

    // Null for a method outside any type: a local function of the top-level statements.
    private static BuildClass? ReadClass(SyntaxNode syntax, SemanticModel model, CancellationToken cancel)
    {
        var parts = syntax.Ancestors().OfType<TypeDeclarationSyntax>().Where(part => part is not ExtensionBlockDeclarationSyntax).Reverse().ToList();
        if (parts.Count == 0 || model.GetDeclaredSymbol(parts[parts.Count - 1], cancel) is not { } type)
        {
            return null;
        }

        var declaration = parts[parts.Count - 1];
        var derives = type.BaseType?.ToDisplayString(Plain) == BaseClass;
        var refused = type.BaseType is { TypeKind: TypeKind.Error };

        List<string> wrong = [];
        if (declaration is not ClassDeclarationSyntax)
        {
            wrong.Add("must be a class");
        }

        if (!declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            wrong.Add("must be partial");
        }

        if (parts.Count > 1)
        {
            wrong.Add("must not be nested");
        }

        if (type.Arity > 0)
        {
            wrong.Add("must not be generic");
        }

        if (type is { TypeKind: TypeKind.Class, IsAbstract: true, IsStatic: false })
        {
            wrong.Add("must not be abstract");
        }

        var fileLocal = parts.Any(part => part.Modifiers.Any(SyntaxKind.FileKeyword));
        if (fileLocal)
        {
            wrong.Add("must not be file-local");
        }

        if (!derives && !refused)
        {
            wrong.Add("must derive directly from IsotopeBuild");
        }

        // Nothing can be added to a type of which a container is not partial, or is seen in its own file only.
        var open = !fileLocal && parts.All(part => !part.Identifier.IsMissing)
            && parts.Take(parts.Count - 1).All(part => part.Modifiers.Any(SyntaxKind.PartialKeyword));
        var key = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new BuildClass(
            fileLocal ? key + " in " + declaration.SyntaxTree.FilePath : key,
            type.BaseType?.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(Plain),
            type.Name,
            open ? string.Join("\n", parts.Select(Header)) : null,
            type.IsAbstract,
            NeedsDeclare(type),
            wrong.Count == 0 ? null : new(Diagnostics.WrongClass, Place.Of(declaration.Identifier), $"Build class '{type.Name}' {string.Join("; ", wrong)}"),
            refused);
    }

    private static string Header(TypeDeclarationSyntax part) =>
        "partial " + part.Keyword.Text
        + (part is RecordDeclarationSyntax record ? " " + record.ClassOrStructKeyword.Text : "")
        + " " + part.Identifier.Text
        + (part.TypeParameterList is { } list ? $"<{string.Join(", ", list.Parameters.Select(parameter => parameter.Identifier.Text))}>" : "");

    // A class that derives from IsotopeBuild, when neither it nor a class between them has a Declare(). An
    // abstract one too, for the classes deriving from it.
    private static bool NeedsDeclare(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString(Plain) == BaseClass)
            {
                return true;
            }

            if (current.GetMembers("Declare").OfType<IMethodSymbol>().Any(member => member.IsOverride && (!member.IsAbstract || SymbolEqualityComparer.Default.Equals(current, type))))
            {
                return false;
            }
        }

        return false;
    }

    // The names in [After(...)], or in [RunsAfter(...)] when orderOnly. Read while the user types, so any
    // argument may be missing or wrong.
    private static void ReadAfter(
        AttributeData attribute, bool orderOnly, IMethodSymbol method, SemanticModel model, ImmutableArray<Dependency>.Builder after,
        ImmutableArray<Problem>.Builder problems, ref bool refused, CancellationToken cancel)
    {
        if (attribute.AttributeConstructor is null
            || attribute.ConstructorArguments is not { Length: 1 } arguments || arguments[0].Kind != TypedConstantKind.Array
            || attribute.ApplicationSyntaxReference?.GetSyntax(cancel) is not AttributeSyntax syntax)
        {
            refused = true;
            return;
        }

        // The attribute may be on another part of a partial method.
        if (syntax.SyntaxTree != model.SyntaxTree)
        {
            model = model.Compilation.GetSemanticModel(syntax.SyntaxTree);
        }

        var shown = orderOnly ? "RunsAfter" : "After";
        var names = arguments[0].IsNull ? [] : arguments[0].Values;
        var written = Written(syntax);
        if (names.IsEmpty)
        {
            problems.Add(NoTarget(written.Count == 1 && arguments[0].IsNull ? written[0] : syntax));
        }

        for (var i = 0; i < names.Length; i++)
        {
            SyntaxNode where = written.Count == names.Length ? written[i] : syntax;
            while (where is ParenthesizedExpressionSyntax parentheses)
            {
                where = parentheses.Expression;
            }

            if (names[i].Kind == TypedConstantKind.Error)
            {
                refused = true;
            }
            else if (names[i].Value is not string name)
            {
                problems.Add(NoTarget(where));
            }
            else if (where is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments: { Count: 1 } operands })
            {
                ReadNameOf(operands[0].Expression, name, where, ref refused);
            }
            else
            {
                after.Add(new(name, Place.Of(where), orderOnly));
            }
        }

        Problem NoTarget(SyntaxNode where) => new(
            Diagnostics.UnknownTarget, Place.Of(where),
            $"[{shown}] names no target; write nameof with a [Target] method of '{method.ContainingType.Name}', or remove [{shown}]");

        void ReadNameOf(ExpressionSyntax operand, string name, SyntaxNode where, ref bool refused)
        {
            var info = model.GetSymbolInfo(operand, cancel);
            var symbols = info.Symbol is { } symbol ? [symbol] : info.CandidateSymbols;
            if (symbols.IsEmpty)
            {
                refused = true;
            }
            // `nameof(Other.Restore)` is the text "Restore", but it is not a target of this class.
            else if (symbols.Any(s => SymbolEqualityComparer.Default.Equals(s.ContainingType, method.ContainingType)))
            {
                after.Add(new(name, Place.Of(where), orderOnly));
            }
            else
            {
                after.Add(new(operand.ToString(), Place.Of(where), orderOnly));
            }
        }
    }

    // One expression per name, when it is written that way.
    private static List<ExpressionSyntax> Written(AttributeSyntax attribute)
    {
        var arguments = attribute.ArgumentList?.Arguments.Select(argument => argument.Expression).ToList() ?? [];
        return arguments.Count != 1 ? arguments : arguments[0] switch
        {
            ArrayCreationExpressionSyntax { Initializer: { } items } => [.. items.Expressions],
            ImplicitArrayCreationExpressionSyntax array => [.. array.Initializer.Expressions],
            CollectionExpressionSyntax list => [.. list.Elements.OfType<ExpressionElementSyntax>().Select(element => element.Expression)],
            _ => arguments,
        };
    }

    // The target's lambda, or null when the method has a wrong shape.
    private static string? Call(IMethodSymbol method, Place place, ImmutableArray<Problem>.Builder problems, ref bool refused)
    {
        // Through `this` or the class, so a target named `ct` or `t0` is not taken for the generated names.
        var owner = method.IsStatic ? method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : "this";
        var call = $"{owner}.@{method.Name}({(method.Parameters.Length == 0 ? "" : "ct")})";
        const string ok = "new global::Isotope.Step(new global::Isotope.Ok())";
        var run = method.ReturnType.ToDisplayString(Qualified) switch
        {
            "global::Isotope.Cmd" or "global::Isotope.Cmd[]" => $"ct => global::Isotope.Sh.Run({call}, ct)",
            "global::Isotope.Step" => $"ct => global::System.Threading.Tasks.Task.FromResult<global::Isotope.Step>({call})",
            "global::System.Threading.Tasks.Task<global::Isotope.Step>" => $"ct => {call}",
            "global::System.Threading.Tasks.Task" => $"async ct => {{ await {call}.ConfigureAwait(false); return {ok}; }}",
            "void" when !method.IsAsync => $"ct => {{ {call}; return global::System.Threading.Tasks.Task.FromResult<global::Isotope.Step>({ok}); }}",
            _ => null,
        };

        // The compiler already reports a type it does not know.
        if (IsUnknown(method.ReturnType) || method.Parameters.Any(p => IsUnknown(p.Type)))
        {
            refused = true;
        }

        var before = problems.Count;
        if (method.MethodKind != MethodKind.Ordinary)
        {
            Wrong("it implements an interface explicitly; write an ordinary method");
        }

        if (method.IsGenericMethod)
        {
            Wrong("it is generic; remove its type parameters");
        }

        if (method.RefKind != RefKind.None)
        {
            Wrong("it returns a reference; remove 'ref'");
        }
        else if (method.ReturnsVoid && method.IsAsync)
        {
            Wrong("it is async void, so its failure would end the process; return Task");
        }
        else if (run is null && !IsUnknown(method.ReturnType))
        {
            Wrong($"it returns '{method.ReturnType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}'; return Cmd, Cmd[], Step, Task<Step>, Task or void");
        }

        if (method.IsVararg || method.Parameters.Length > 1
            || method.Parameters.Any(p => p.RefKind != RefKind.None || (!IsUnknown(p.Type) && p.Type.ToDisplayString(Qualified) != "global::System.Threading.CancellationToken")))
        {
            Wrong("its parameters are not allowed; take nothing or one CancellationToken");
        }

        return problems.Count == before && !refused ? run : null;

        void Wrong(string reason) => problems.Add(new(Diagnostics.WrongMethod, place, $"'{method.Name}' cannot be a target: {reason}"));
    }

    // Also inside `Cmmd[]` and `Task<Stp>`.
    private static bool IsUnknown(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsUnknown(array.ElementType),
        INamedTypeSymbol named => named.TypeKind == TypeKind.Error || named.TypeArguments.Any(IsUnknown),
        _ => type.TypeKind == TypeKind.Error,
    };

    // What to report and to add, class by class.
    private static List<Output> Check(List<Method> methods)
    {
        var outputs = new List<Output>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bases = new HashSet<string?>(methods.Select(method => method.Class?.BaseKey));
        foreach (var group in methods.GroupBy(method => method.Class?.Key))
        {
            var problems = group.SelectMany(method => method.Problems.Items).ToList();
            if (group.Select(method => method.Class?.Wrong).FirstOrDefault(wrong => wrong is not null) is { } wrongClass)
            {
                problems.Add(wrongClass);
            }

            var type = group.First().Class;
            var targets = group.Where(method => method is { IsTarget: true, Name: not null }).ToList();
            problems.AddRange(SameNames(targets));
            problems.AddRange(UnknownTargets([.. group], targets));
            problems.AddRange(Loops(targets));

            var file = new string([.. (type?.Key ?? "").Replace("global::", "").Select(c => char.IsLetterOrDigit(c) || c == '.' ? c : '_')]);
            // File names ignore case, class names do not; a name taken twice would throw.
            while (!files.Add(file))
            {
                file += "_";
            }

            // With a mistake, an empty list: CS0534 would hide the message that helps.
            var wrong = problems.Count > 0 || group.Any(method => method.Refused || method.Class is { Refused: true });
            var source = type?.Header is null || (wrong && !type.NeedsDeclare) ? null : Write(type, wrong ? [] : Order(targets), isSealed: !type.IsAbstract && !bases.Contains(type.Key));
            outputs.Add(new Output(file + ".g.cs", source, new([.. problems])));
        }

        return outputs;
    }

    private static IEnumerable<Problem> SameNames(List<Method> targets)
    {
        var first = new Dictionary<string, string>();
        foreach (var target in targets)
        {
            var name = Kebab.From(target.Name!);
            if (!first.TryGetValue(name, out var other))
            {
                first.Add(name, target.Name!);
            }
            else if (other == target.Name)
            {
                yield return new(Diagnostics.SameName, target.Place, $"'{target.Name}' is already a target; give this method another name");
            }
            else
            {
                yield return new(Diagnostics.SameName, target.Place, $"'{target.Name}' and '{other}' are both the target '{name}'; rename one of them");
            }
        }
    }

    // A method with [After] only is reported on its own, not again by what runs after it.
    private static IEnumerable<Problem> UnknownTargets(List<Method> methods, List<Method> targets)
    {
        var known = new HashSet<string?>(methods.Select(method => method.Name));
        foreach (var method in methods)
        {
            foreach (var dependency in method.After.Items.Where(dependency => !known.Contains(dependency.Name)))
            {
                var others = string.Join(", ", targets.Select(target => target.Name).Where(name => name != method.Name).Distinct());
                yield return new(Diagnostics.UnknownTarget, dependency.Place,
                    $"'{dependency.Name}' is not a [Target] method of '{method.Class?.Name}'; "
                    + (others.Length == 0 ? "it has no other target" : "the other targets are: " + others));
            }
        }
    }

    // Each [After] name that closes a loop, met in declaration order.
    // ponytail: recursive, one stack frame per dependency, as the Planner.
    private static List<Problem> Loops(List<Method> targets)
    {
        var problems = new List<Problem>();
        var done = new HashSet<Method>();
        var path = new List<string>();
        foreach (var target in targets)
        {
            Visit(target);
        }

        return problems;

        void Visit(Method target)
        {
            if (!done.Add(target))
            {
                return;
            }

            path.Add(target.Name!);
            foreach (var dependency in target.After.Items)
            {
                var start = path.IndexOf(dependency.Name);
                if (start >= 0)
                {
                    var loop = string.Join(" -> ", path.Skip(start).Append(dependency.Name));
                    problems.Add(new(Diagnostics.Loop, dependency.Place, $"Targets wait for each other: {loop}; remove one of these [{(dependency.OrderOnly ? "RunsAfter" : "After")}] names"));
                }
                else
                {
                    // Several with one name: an ISO004, and any of them may close a loop.
                    foreach (var next in targets.Where(other => other.Name == dependency.Name))
                    {
                        Visit(next);
                    }
                }
            }

            path.RemoveAt(path.Count - 1);
        }
    }

    // Declaration order, dependencies first. Only for targets without a mistake: in a loop, it would not end.
    private static List<Method> Order(List<Method> targets)
    {
        // ponytail: quadratic, fine for the tens of targets a build has
        var ordered = new List<Method>();
        var done = new HashSet<string>();
        while (targets.Count > 0)
        {
            var next = targets.FindIndex(target => target.After.Items.All(dependency => done.Contains(dependency.Name)));
            ordered.Add(targets[next]);
            done.Add(targets[next].Name!);
            targets.RemoveAt(next);
        }

        return ordered;
    }

    private static string Write(BuildClass type, List<Method> targets, bool isSealed)
    {
        var source = new StringBuilder("// <auto-generated/>\n#nullable enable\n#pragma warning disable\n\n");
        // `@` before every user name: any of them may be a keyword.
        if (type.Namespace.Length > 0)
        {
            source.Append("namespace @").Append(type.Namespace.Replace(".", ".@")).Append(";\n\n");
        }

        // Sealed, as analyzers ask (CA1852). Not when a class with targets derives from it: that one is an
        // ISO005, and the compiler's own errors about a sealed base would bury it.
        var parts = type.Header!.Split('\n');
        for (var i = 0; i < parts.Length; i++)
        {
            source.Append(isSealed && i == parts.Length - 1 ? "sealed " : "").Append(parts[i]).Append("\n{\n");
        }

        source.Append("    protected override global::System.Collections.Generic.IReadOnlyList<global::Isotope.Target> Declare()\n    {\n");

        for (var i = 0; i < targets.Count; i++)
        {
            source.Append($"        var t{i} = new global::Isotope.Target({SymbolDisplay.FormatLiteral(Kebab.From(targets[i].Name!), quote: true)}, {targets[i].Call}");
            var dependencies = targets[i].After.Items.Where(dependency => !dependency.OrderOnly).Select(dependency => dependency.Name).Distinct().ToList();
            foreach (var dependency in dependencies)
            {
                source.Append($", t{targets.FindIndex(target => target.Name == dependency)}");
            }

            source.Append(')');
            // A name in both attributes is a dependency, which already orders.
            var waits = targets[i].After.Items.Where(dependency => dependency.OrderOnly && !dependencies.Contains(dependency.Name)).Select(dependency => dependency.Name).Distinct().ToList();
            if (waits.Count > 0)
            {
                source.Append(" { RunsAfter = [").Append(string.Join(", ", waits.Select(wait => $"t{targets.FindIndex(target => target.Name == wait)}"))).Append("] }");
            }

            source.Append(";\n");
        }

        return source
            .Append("        return [").Append(string.Join(", ", targets.Select((_, i) => $"t{i}"))).Append("];\n    }\n")
            .Append(string.Concat(parts.Select(_ => "}\n")))
            .ToString();
    }
}
