# Isotope.Mcp

Serves an [Isotope](https://www.nuget.org/packages/Isotope) build's targets to agents over the
[Model Context Protocol](https://modelcontextprotocol.io) (stdio). Give your build class to
`IsotopeMcp.Run` in `build.cs`:

```csharp
#:package Isotope.Mcp@0.3.0
#:package Isotope.DotNet@0.3.0
using Isotope;
using Isotope.Mcp;

return await IsotopeMcp.Run(new MyBuild(args));

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    string Configuration => Option("Release");   // --configuration

    [Target]
    Cmd Restore() => DotNet.Restore();

    [Target, After(nameof(Restore))]
    Cmd Compile() => DotNet.Build(configuration: Configuration, noRestore: true);

    [Target, After(nameof(Compile))]
    Cmd Test() => DotNet.Test(configuration: Configuration, noBuild: true);
}
```

Both packages bring `Isotope` in. **This file needs version 0.3.0 or later.** If 0.3.0 is not on
[NuGet](https://www.nuget.org/packages/Isotope.Mcp) yet, use `Target` values, which work with 0.2.0:

```csharp
#:package Isotope.Mcp@0.3.0
using Isotope;
using Isotope.Mcp;

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore"], ct), restore);

return await IsotopeMcp.Run(args, restore, compile);
```

Without `--mcp`, the build runs as usual. With `dotnet run build.cs -- --mcp` it serves
three tools: `isotope_targets`, `isotope_plan` and `isotope_run`, which returns one typed outcome per
target instead of a log.

Setup for Claude Code and other clients:
[Use Isotope from an agent](https://atypical-consulting.github.io/Isotope/agents.html).
