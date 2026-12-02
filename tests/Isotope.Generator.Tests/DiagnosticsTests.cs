namespace Isotope.Generator.Tests;

public class DiagnosticsTests
{
    [Test]
    public async Task Valid_classes_report_nothing()
    {
        await Assert.That(GeneratorRun.Errors("""
            using Isotope;

            return await new GlobalBuild(args).Run();

            // Private, static, async, cancellable and keyword-named targets; a forward reference; two parts.
            partial class GlobalBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After(nameof(@class), nameof(GlobalBuild.Restore))]
                Cmd[] Pack() => [new("dotnet", "pack")];

                [Target]
                public static Cmd Restore() => new("dotnet", "restore");

                [Target, After([nameof(Restore)])]
                Step @class() => throw null!;

                [Target, After("Re" + "store", nameof(Restore))]
                async Task<Step> Push(CancellationToken ct) { await Task.Delay(1, ct); throw null!; }
            }

            namespace @namespace.Inner
            {
                sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
                {
                    [Target, After(targets: ["Restore"])]
                    Cmd TestAot() => new("dotnet", "test");

                    [Target]
                    Cmd Restore() => new("dotnet", "restore");

                    [Target, After(new[] { nameof(Restore), nameof(TestAot) })]
                    Cmd _Under_score() => new("dotnet", "test");
                }

                // The compiler keeps only a partial method's attributes, wherever they are.
                partial class Split(string[] args) : IsotopeBuild(args)
                {
                    [Target] private partial Cmd One();
                    [After(nameof(Two))] private partial Cmd One() => new("dotnet");
                    [Target] Cmd Two() => new("dotnet");
                }
            }
            """,
            "partial class GlobalBuild { [Isotope.Target, Isotope.After(nameof(Pack))] Isotope.Cmd Last() => new(\"dotnet\"); }"))
            .IsEmpty();
    }
}
