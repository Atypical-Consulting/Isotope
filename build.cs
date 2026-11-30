#:project src/Isotope/Isotope.csproj
// Isotope builds itself: CI and the release run `dotnet run build.cs -- <targets>`.
using Isotope;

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
    // Sh.Run does not add .exe on Windows (#35).
    var binary = OperatingSystem.IsWindows() ? "Isotope.Tests.exe" : "Isotope.Tests";
    return publish is Ok ? await Sh.Run(Path.Combine("artifacts", "aot-tests", binary), [], ct) : publish;
}, compile);
Target pack = new("pack", ct => Sh.Run("dotnet", ["pack", "src/Isotope", "--no-build", "-c", config, "-o", "artifacts/pkg"], ct), compile);

return await Build.Run(args, restore, compile, test, testAot, pack);
