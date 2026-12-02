#:package Isotope@VERSION
#:property TreatWarningsAsErrors=true
// Fixture of scripts/check-package.sh, which replaces VERSION (#81).
using Isotope;

return await new PackageBuild(args).Run();

partial class PackageBuild(string[] args) : IsotopeBuild(args)
{
    string Tool => Option("dotnet");

    [Target, After(nameof(ShowVersion))]
    Cmd[] ShowHelp() => [new(Tool, "--list-runtimes"), new(Tool, "--list-sdks")];

    [Target]
    Cmd ShowVersion() => new(Tool, "--version");

    [Target, After(nameof(ShowHelp))]
    Step CheckNothing() => new CheckFailed("the check ran");

    [Target]
    async Task<Step> Push(CancellationToken ct)
    {
        if (Require("api-key", out var key) is { } missing) return missing;
        return await Sh.Run(Tool, [key], ct);
    }
}
