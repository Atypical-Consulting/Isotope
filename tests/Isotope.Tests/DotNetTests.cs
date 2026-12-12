namespace Isotope.Tests;

public class DotNetTests
{
    // Verb, project, options, extra: in that order, one string per argument.
    private static async Task Is(Cmd command, params string[] args)
    {
        await Assert.That(command.Tool).IsEqualTo("dotnet");
        await Assert.That(string.Join(" | ", command.Args)).IsEqualTo(string.Join(" | ", args));
    }

    [Test]
    public async Task Commands_without_options_are_the_bare_verb()
    {
        await Is(DotNet.Restore(), "restore");
        await Is(DotNet.Build(), "build");
        await Is(DotNet.Test(), "test");
        await Is(DotNet.Pack(), "pack");
        await Is(DotNet.Publish(), "publish");
        await Is(DotNet.NuGetPush("a.nupkg"), "nuget", "push", "a.nupkg");
    }

    [Test]
    public async Task Commands_all_options_are_verb_project_options_then_extra()
    {
        string[] extra = ["-v", "quiet"];
        await Is(DotNet.Restore("src/X", extra), "restore", "src/X", "-v", "quiet");
        await Is(DotNet.Build("src/X", "Debug", noRestore: true, extra), "build", "src/X", "-c", "Debug", "--no-restore", "-v", "quiet");
        await Is(DotNet.Test("tests/X", "Debug", noBuild: true, extra), "test", "tests/X", "-c", "Debug", "--no-build", "-v", "quiet");
        await Is(DotNet.Pack("src/X", "Debug", noBuild: true, "out", extra), "pack", "src/X", "-c", "Debug", "--no-build", "-o", "out", "-v", "quiet");
        await Is(DotNet.Publish("src/X", "Debug", noRestore: true, "out", extra), "publish", "src/X", "-c", "Debug", "--no-restore", "-o", "out", "-v", "quiet");
        await Is(DotNet.NuGetPush("a.nupkg", "nuget.org", skipDuplicate: true, extra), "nuget", "push", "a.nupkg", "--source", "nuget.org", "--skip-duplicate", "-v", "quiet");
    }

    [Test]
    public async Task Commands_one_option_at_a_time_add_only_that_option()
    {
        await Is(DotNet.Restore(extra: ["--locked-mode"]), "restore", "--locked-mode");
        await Is(DotNet.Build(configuration: "Release"), "build", "-c", "Release");
        await Is(DotNet.Build(noRestore: true), "build", "--no-restore");
        await Is(DotNet.Test(configuration: "Release"), "test", "-c", "Release");
        await Is(DotNet.Test(noBuild: true), "test", "--no-build");
        await Is(DotNet.Pack(configuration: "Release"), "pack", "-c", "Release");
        await Is(DotNet.Pack(noBuild: true), "pack", "--no-build");
        await Is(DotNet.Pack(output: "my out"), "pack", "-o", "my out");
        await Is(DotNet.Publish(configuration: "Release"), "publish", "-c", "Release");
        await Is(DotNet.Publish(noRestore: true), "publish", "--no-restore");
        await Is(DotNet.Publish(output: "my out"), "publish", "-o", "my out");
        await Is(DotNet.NuGetPush("*.nupkg", source: "feed"), "nuget", "push", "*.nupkg", "--source", "feed");
        await Is(DotNet.NuGetPush("*.nupkg", skipDuplicate: true), "nuget", "push", "*.nupkg", "--skip-duplicate");
    }
}
