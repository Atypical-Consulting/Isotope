# Isotope.Mcp

Serves an [Isotope](https://www.nuget.org/packages/Isotope) build's targets to agents over the
[Model Context Protocol](https://modelcontextprotocol.io) (stdio). Replace `Build.Run` with
`IsotopeMcp.Run` in `build.cs`:

```csharp
#:package Isotope.Mcp@0.1.0
using Isotope;
using Isotope.Mcp;

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore"], ct), restore);

return await IsotopeMcp.Run(args, restore, compile);
```

Without `--mcp` it behaves exactly like `Build.Run`. With `dotnet run build.cs -- --mcp` it serves
three tools: `isotope_targets`, `isotope_plan` and `isotope_run`, which returns one typed outcome per
target instead of a log.

Setup for Claude Code and other clients:
[Use Isotope from an agent](https://atypical-consulting.github.io/Isotope/agents.html).
