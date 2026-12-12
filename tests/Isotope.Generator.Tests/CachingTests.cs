using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Isotope.Generator.Tests;

public class CachingTests
{
    private const string Source = """
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Restore() => new("dotnet");
            [Target, After(nameof(Restore))] Cmd Compile() => new("dotnet");
        }
        partial class Other(string[] args) : IsotopeBuild(args) { [Target] Cmd Test() => new("dotnet"); }
        """;

    // Longer, on more lines, and above other targets: every place after it moves.
    [Test]
    [Arguments("new(\"dotnet\");", "new(\n\n\"dotnet\", \"restore\");")]
    [Arguments("using Isotope;", "using Isotope;\n// a comment")]
    public async Task Body_edit_reuses_the_output(string before, string after)
    {
        var (first, second) = Edit(Source, Source.Replace(before, after, StringComparison.Ordinal));

        await Assert.That(Reasons(second, "Classes")).IsEquivalentTo([IncrementalStepRunReason.Unchanged, IncrementalStepRunReason.Unchanged]);
        await Assert.That(Outputs(second)).IsEquivalentTo([IncrementalStepRunReason.Cached, IncrementalStepRunReason.Cached]);
        await Assert.That(second.GeneratedTrees.Length).IsEqualTo(first.GeneratedTrees.Length).And.IsEqualTo(2);
    }

    // The same for a class with a mistake, when the mistake does not move.
    [Test]
    public async Task Edit_below_an_error_reuses_the_output()
    {
        var wrong = Source.Replace("[Target] Cmd Restore", "[Target, After(\"Nope\")] Cmd Restore", StringComparison.Ordinal);
        var (first, second) = Edit(wrong, wrong + "\n// a comment");

        await Assert.That(first.Diagnostics.Length).IsEqualTo(1);
        await Assert.That(Outputs(second)).IsEquivalentTo([IncrementalStepRunReason.Cached, IncrementalStepRunReason.Cached]);
    }

    // The guard of the tests above: an edit that matters does run the output again, for its class only.
    [Test]
    public async Task New_dependency_runs_the_output_of_its_class()
    {
        var (_, second) = Edit(Source, Source.Replace("[Target] Cmd Restore", "[Target] Cmd Clean() => new(\"dotnet\"); [Target, After(nameof(Clean))] Cmd Restore", StringComparison.Ordinal));

        await Assert.That(Outputs(second)).IsEquivalentTo([IncrementalStepRunReason.Modified, IncrementalStepRunReason.Cached]);
    }

    [Test]
    public async Task Error_follows_an_edit_above_it()
    {
        var wrong = Source.Replace("nameof(Restore)", "\"Restor\"", StringComparison.Ordinal);
        var (first, second) = Edit(wrong, "// one line more\n" + wrong);

        await Assert.That(Line(first)).IsEqualTo(4);
        await Assert.That(Line(second)).IsEqualTo(5);

        static int Line(GeneratorDriverRunResult run) => run.Diagnostics.Single().Location.GetLineSpan().StartLinePosition.Line;
    }

    private static (GeneratorDriverRunResult First, GeneratorDriverRunResult Second) Edit(string before, string after)
    {
        var compilation = GeneratorRun.Compile(before);
        var tree = compilation.SyntaxTrees[0];
        var driver = GeneratorRun.Driver().RunGenerators(compilation);
        var edited = compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(after, path: tree.FilePath));
        return (driver.GetRunResult(), driver.RunGenerators(edited).GetRunResult());
    }

    private static IEnumerable<IncrementalStepRunReason> Reasons(GeneratorDriverRunResult run, string step) =>
        run.Results.Single().TrackedSteps[step].SelectMany(steps => steps.Outputs).Select(output => output.Reason);

    private static IEnumerable<IncrementalStepRunReason> Outputs(GeneratorDriverRunResult run) =>
        run.Results.Single().TrackedOutputSteps.SelectMany(steps => steps.Value).SelectMany(steps => steps.Outputs).Select(output => output.Reason);
}
