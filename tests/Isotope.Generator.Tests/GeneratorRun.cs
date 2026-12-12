using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Isotope.Generator.Tests;

/// <summary>Compiles a small source with the generator, as the user's compiler does.</summary>
internal static partial class GeneratorRun
{
    private const string Usings = "global using System; global using System.Threading; global using System.Threading.Tasks;";

    // The test host's own assemblies, Isotope.dll among them.
    private static readonly MetadataReference[] References =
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
    /// What the user's compiler shows for <paramref name="sources"/>: every error, and any CS8785 (the
    /// generator threw). A missing entry point is not one: most sources here are only a class.
    /// </summary>
    public static List<Diagnostic> Errors(params string[] sources)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(sources), out var output, out var reported);
        return
        [
            .. reported.Concat(output.GetDiagnostics()).Where(diagnostic =>
                diagnostic.Id == "CS8785" || (diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Id != "CS5001")),
        ];
    }

    /// <summary>The message of the only error, or of every error, one per line.</summary>
    public static string Message(string source) =>
        string.Join('\n', Errors(source).Select(error => error.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>
    /// Fails unless the errors of <paramref name="marked"/> are exactly its marks, such as
    /// <c>{|ISO001:nameof(Nope)|}</c>: an id, and the exact text it is reported on.
    /// </summary>
    public static async Task Reports(string marked)
    {
        List<string> expected = [];
        Stack<(string Id, int Start)> open = [];
        var source = "";
        for (var i = 0; i < marked.Length;)
        {
            if (Mark().Match(marked, i) is { Success: true } mark)
            {
                open.Push((mark.Groups["id"].Value, source.Length));
                i += mark.Length;
            }
            else if (marked.AsSpan(i).StartsWith("|}"))
            {
                var (id, start) = open.Pop();
                expected.Add(Show(id, start, source[start..]));
                i += 2;
            }
            else
            {
                source += marked[i++];
            }
        }

        var text = SourceText.From(source);
        var actual = Errors(source).Select(error => error.Location.GetLineSpan() is { Path: "build.cs" } place
            ? Show(error.Id, text.Lines.GetPosition(place.StartLinePosition), text.ToString(text.Lines.GetTextSpan(place.Span)))
            : $"{error.Id} generated: {error.GetMessage(System.Globalization.CultureInfo.InvariantCulture)}");
        await Assert.That(string.Join('\n', actual.Order(StringComparer.Ordinal))).IsEqualTo(string.Join('\n', expected.Order(StringComparer.Ordinal)));
    }

    private static string Show(string id, int start, string text) => $"{id} at {start}: {text}";

    [GeneratedRegex(@"\G\{\|(?<id>[A-Z]+[0-9]+):")]
    private static partial Regex Mark();
}
