#:package Isotope.DotNet@VERSION
#:property TreatWarningsAsErrors=true
// Fixture of scripts/check-package.sh, which replaces VERSION (#83): only Isotope.DotNet is referenced, and
// the real dotnet accepts every argument that its six commands write.
using Isotope;

return await new DotNetBuild(args).Run();

partial class DotNetBuild(string[] args) : IsotopeBuild(args)
{
    string Tests => Option("tests/T");

    [Target]
    Cmd[] Restore() => [DotNet.Restore("src/Lib"), DotNet.Restore("tests/T", extra: ["-v", "quiet"])];

    [Target, After(nameof(Restore))]
    Cmd[] Compile() => [DotNet.Build("src/Lib", "Release", noRestore: true, extra: ["-p:Version=1.2.3"]), DotNet.Build("tests/T", "Release", noRestore: true)];

    [Target, After(nameof(Compile))]
    Cmd Test() => DotNet.Test(Tests, "Release", noBuild: true, extra: ["-v", "quiet"]);

    [Target, After(nameof(Compile))]
    Cmd Pack() => DotNet.Pack("src/Lib", "Release", noBuild: true, output: "pkg", extra: ["-p:Version=1.2.3"]);

    // After Pack: without --no-build, publish builds again, and Pack reads those files.
    [Target, After(nameof(Pack))]
    Cmd Publish() => DotNet.Publish("src/Lib", "Release", noRestore: true, output: "pub", extra: ["-p:Version=1.2.3"]);

    [Target, After(nameof(Pack))]
    Cmd Push() => DotNet.NuGetPush("pkg/*.nupkg", source: Path.GetFullPath("feed"), skipDuplicate: true, extra: ["--timeout", "60"]);
}
