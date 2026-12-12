using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Isotope.Tests;

public class DotNetSurfaceTests
{
    private const string Rule = "Isotope.DotNet is six dotnet commands with their common options, and stays that size: "
        + "everything else goes through `extra`. A new parameter needs two repositories that pass it through "
        + "`extra`, and an issue (see CLAUDE.md).";

    [Test]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(DotNet))]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Trimming can only hide a type: the JIT run sees them all.")]
    public async Task DotNet_public_surface_is_six_commands()
    {
        var surface = typeof(DotNet).GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m is MethodInfo method ? $"{m.Name}({string.Join(", ", method.GetParameters().Select(p => p.Name))})" : m.Name)
            .Order(StringComparer.Ordinal);

        await Assert.That(string.Join('\n', surface)).IsEqualTo("""
            Build(project, configuration, noRestore, extra)
            NuGetPush(package, source, skipDuplicate, extra)
            Pack(project, configuration, noBuild, output, extra)
            Publish(project, configuration, noRestore, output, extra)
            Restore(project, extra)
            Test(project, configuration, noBuild, extra)
            """.ReplaceLineEndings("\n")).Because(Rule);

        var types = typeof(DotNet).Assembly.GetExportedTypes().Select(t => t.Name);
        await Assert.That(string.Join('\n', types)).IsEqualTo("DotNet").Because(Rule);
    }
}
