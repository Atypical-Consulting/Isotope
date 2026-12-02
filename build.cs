#:project src/Isotope.Mcp/Isotope.Mcp.csproj
// Isotope builds itself: CI and the release run `dotnet run build.cs -- <targets>`, and agents reach
// the same targets over MCP with `dotnet run build.cs -- --mcp` (.mcp.json).
using Isotope;
using Isotope.Mcp;

var config = new Params(args).Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore", "-c", config], ct), restore);
Target test = new("test", ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);
Target testAot = new("test-aot", async ct =>
{
    // Runs beside `test` and `pack`, which read the same bin/obj: restore and compile already wrote
    // them (restore carries the host RID because the test project sets PublishAot), so the publish
    // writes only its own RID folders and artifacts/aot-tests (#39).
    var publish = await Sh.Run("dotnet", ["publish", "tests/Isotope.Tests", "--no-restore", "-p:BuildProjectReferences=false", "-c", config, "-o", "artifacts/aot-tests"], ct);
    return publish is Ok ? await Sh.Run(Path.Combine("artifacts", "aot-tests", "Isotope.Tests"), [], ct) : publish;
}, compile);
// The three packages ship together, with one version (release-please-config.json).
Cmd Pack(string project) => new("dotnet", "pack", project, "--no-build", "-c", config, "-o", "artifacts/pkg");
Target pack = new("pack", ct => Sh.Run([Pack("src/Isotope"), Pack("src/Isotope.DotNet"), Pack("src/Isotope.Mcp")], ct), compile);

return await IsotopeMcp.Run(args, restore, compile, test, testAot, pack);
