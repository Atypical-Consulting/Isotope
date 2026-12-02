using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Isotope.Generator.Tests;

/// <summary>Compiles a small source with the generator, as the user's compiler does.</summary>
static class GeneratorRun
{
    const string Usings = "global using System; global using System.Threading; global using System.Threading.Tasks;";

    // The test host's own assemblies, Isotope.dll among them.
    static readonly MetadataReference[] References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))];

    // Roslyn 5.0.0 knows C# 14 at most: a target that returns a Step throws instead of using a C# 15
    // union conversion. The generator only reads its declaration.
    public static CSharpCompilation Compile(params string[] sources) => CSharpCompilation.Create(
        "build",
        [.. sources.Append(Usings).Select((text, i) => CSharpSyntaxTree.ParseText(text, path: i == 0 ? "build.cs" : $"part{i}.cs"))],
        References,
        new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));

    public static GeneratorDriver Driver() => CSharpGeneratorDriver.Create(
        [new BuildGenerator().AsSourceGenerator()],
        driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    /// <summary>
    /// Every error, and every warning of the generator driver (CS8785: the generator threw), as
    /// <c>ISO001 (6,20) message</c>, in the order of the source.
    /// </summary>
    public static string[] Errors(params string[] sources)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(sources), out var output, out var reported);
        return
        [
            .. reported.Concat(output.GetDiagnostics())
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error || diagnostic.Id.StartsWith("CS87", StringComparison.Ordinal))
                .OrderBy(diagnostic => diagnostic.Location.GetLineSpan().Path, StringComparer.Ordinal)
                .ThenBy(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition)
                .ThenBy(diagnostic => diagnostic.Id, StringComparer.Ordinal)
                .Select(diagnostic =>
                {
                    var start = diagnostic.Location.GetLineSpan().StartLinePosition;
                    return $"{diagnostic.Id} ({start.Line + 1},{start.Character + 1}) {diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}";
                }),
        ];
    }

    /// <summary><see cref="Errors"/> without the messages.</summary>
    public static string[] Places(params string[] sources) => [.. Errors(sources).Select(error => error[..(error.IndexOf(')') + 1)])];
}
