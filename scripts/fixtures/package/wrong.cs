#:package Isotope@VERSION
// Fixture of scripts/check-package.sh: one of each mistake (#82). Moving a line moves the places it checks.
using Isotope;

return await new WrongBuild(args).Run();

partial class WrongBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Restore() => new("dotnet", "restore");
    [Target, After("Restor")]
    Cmd Compile() => new("dotnet", "build");

    [Target, After(nameof(Test))]
    int Test() => 1;

    [Target]
    Cmd compile() => new("dotnet", "build");

    [After(nameof(Compile))]
    Cmd Pack() => new("dotnet", "pack");
}

abstract partial class AbstractBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Restore() => new("dotnet", "restore");
}
