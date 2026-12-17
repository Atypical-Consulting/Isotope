![Isotope banner](.github/banner.png)

# Isotope

Build automation for .NET, written in plain C#. Targets are code, failures are values, and the whole
thing compiles to Native AOT.

Isotope takes the good idea behind [NUKE](https://github.com/nuke-build/nuke), builds as a typed C#
program, and keeps the core small enough to stay maintained:

- **No reflection, no static state.** Everything is explicit, trimmable and AOT-compatible.
- **Failures are values.** Target outcomes and errors are C# 15 `union` types, so the compiler forces
  every case to be handled.
- **No tool wrappers in the core.** `Sh.Run` starts any process with an argument list (no quoting
  bugs); wrapping every CLI is what sank NUKE's maintenance. Only `dotnet` has short
  calls, six of them, in a separate package.
- **Parallel by default.** Independent targets run together; the dependency graph is the only limit.
- **No bootstrap scripts.** A build is a single file run with `dotnet run build.cs`.

> Status: released on [NuGet](https://www.nuget.org/packages/Isotope) ([changelog](https://github.com/Atypical-Consulting/Isotope/blob/dev/CHANGELOG.md)). Pre-1.0, so a breaking change bumps the minor version. Requires the .NET 11 SDK. Your projects can stay on an older .NET ([how that works](https://atypical-consulting.github.io/Isotope/getting-started.html#older-dotnet)).

Documentation: [atypical-consulting.github.io/Isotope](https://atypical-consulting.github.io/Isotope/) (getting started, concepts, API reference, agents).

## Example

**This example needs version 0.3.0 or later.** If 0.3.0 is not on
[NuGet](https://www.nuget.org/packages/Isotope.DotNet) yet, the example does not work: start
[without a class](#without-a-class) instead, which works with 0.2.0.

```csharp
#:package Isotope.DotNet@0.5.0
using Isotope;

return await new MyBuild(args).Run();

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

```sh
dotnet run build.cs -- test --configuration Debug
```

Each method marked `[Target]` is a target:
[A build as a class](https://atypical-consulting.github.io/Isotope/concepts.html#class). The package
`Isotope.DotNet` adds [six short `dotnet` commands](https://atypical-consulting.github.io/Isotope/api.html#dotnet)
and brings `Isotope` in. Any other tool runs with `new Cmd("npm", "ci")`.

Isotope builds itself with a class:
[`build.cs`](https://github.com/Atypical-Consulting/Isotope/blob/dev/build.cs) at the root of this
repository is the build that CI and the release run.

Run with no arguments to list the targets. The exit code is `0` when every target succeeded, `1` when
one did not, and `2` for a usage error (no or unknown target name) or a broken graph. Usage errors
go to standard error, so they still show when standard output is redirected. A bare `--` ends the
options: every argument after it is a target name. A target can also be named as its method is written
(`CheckCoverage` for `check-coverage`), and `--skip a,b` runs a target without some of its dependencies,
as in NUKE. Reference:
[`Params`](https://atypical-consulting.github.io/Isotope/api.html#params),
[`Build.Run`](https://atypical-consulting.github.io/Isotope/api.html#build-run),
[`Reporter`](https://atypical-consulting.github.io/Isotope/api.html#reporter-write),
[`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run),
[`Executor`](https://atypical-consulting.github.io/Isotope/api.html#executor-run)
(source in [`docs/api.html`](https://github.com/Atypical-Consulting/Isotope/blob/dev/docs/api.html)).

### Without a class

The same build with `Target` values, on the `Isotope` package alone:

```csharp
#:package Isotope@0.5.0
using Isotope;

var p = new Params(args);
var config = p.Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "-c", config, "--no-restore"], ct), restore);
Target test    = new("test",    ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);

return await Build.Run(args, restore, compile, test);
```

## Use from an agent

Add the package `Isotope.Mcp` and `using Isotope.Mcp;`, return `IsotopeMcp.Run(new MyBuild(args))`, and
`dotnet run build.cs -- --mcp` serves the same targets to Claude Code or any MCP client: three tools
that list, plan and run them, with one typed outcome per target instead of a log. This repository
does it with its own [`.mcp.json`](https://github.com/Atypical-Consulting/Isotope/blob/dev/.mcp.json). Setup and timeouts:
[Use Isotope from an agent](https://atypical-consulting.github.io/Isotope/agents.html).

## Development

```sh
dotnet run build.cs -- test test-aot    # restore, compile, then the tests in JIT and Native AOT
dotnet run build.cs -- pack             # the three NuGet packages, in artifacts/pkg
```

Every change follows TDD with [TUnit](https://tunit.dev). CI runs `dotnet run build.cs -- test test-aot pack`
on Linux, macOS and Windows. See [CLAUDE.md](https://github.com/Atypical-Consulting/Isotope/blob/dev/CLAUDE.md) for the design rules.

## License

MIT
