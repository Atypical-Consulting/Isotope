#:project src/Isotope.Mcp/Isotope.Mcp.csproj
#:project src/Isotope.DotNet/Isotope.DotNet.csproj
// Isotope builds itself: CI and the release run `dotnet run build.cs -- <targets>`, and agents reach
// the same targets over MCP with `dotnet run build.cs -- --mcp` (.mcp.json).
using Isotope;
using Isotope.Mcp;

return await IsotopeMcp.Run(new RepoBuild(args));

internal partial class RepoBuild(string[] args) : IsotopeBuild(args)
{
    private string Configuration => Option("Release");   // --configuration

    [Target]
    private Cmd Restore() => DotNet.Restore();

    [Target, After(nameof(Restore))]
    private Cmd Compile() => DotNet.Build(configuration: Configuration, noRestore: true);

    [Target, After(nameof(Compile))]
    private Cmd Test() => DotNet.Test(configuration: Configuration, noBuild: true);

    // Runs beside Test and Pack, which read the same bin/obj: Restore and Compile already wrote them
    // (Restore carries the host RID because the test project sets PublishAot), so the publish writes
    // only its own RID folders and artifacts/aot-tests (#39).
    [Target, After(nameof(Compile))]
    private Cmd[] TestAot() =>
    [
        DotNet.Publish("tests/Isotope.Tests", Configuration, noRestore: true, output: "artifacts/aot-tests", extra: ["-p:BuildProjectReferences=false"]),
        new(Path.Combine("artifacts", "aot-tests", "Isotope.Tests")),
    ];

    // The three packages ship together, with one version (release-please-config.json).
    [Target, After(nameof(Compile))]
    private Cmd[] Pack() => [PackOne("src/Isotope"), PackOne("src/Isotope.DotNet"), PackOne("src/Isotope.Mcp")];

    private Cmd PackOne(string project) => DotNet.Pack(project, Configuration, noBuild: true, output: "artifacts/pkg");
}
