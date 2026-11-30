# Isotope

Build automation for .NET, written in plain C#. Targets are code, failures are values, and the whole
thing compiles to Native AOT.

Isotope takes the good idea behind [NUKE](https://github.com/nuke-build/nuke), builds as a typed C#
program, and keeps the core small enough to stay maintained:

- **No reflection, no static state.** Everything is explicit, trimmable and AOT-compatible.
- **Failures are values.** Target outcomes and errors are C# 15 `union` types, so the compiler forces
  every case to be handled.
- **No tool wrappers in the core.** `Sh.Run` starts any process with an argument list (no quoting
  bugs); wrapping every CLI is what sank NUKE's maintenance.
- **Parallel by default.** Independent targets run together; the dependency graph is the only limit.
- **No bootstrap scripts.** A build is a single file run with `dotnet run build.cs`.

> Status: pre-release (v0.1 in progress). Requires the .NET 11 SDK.

Documentation: [atypical-consulting.github.io/Isotope](https://atypical-consulting.github.io/Isotope/) (getting started, concepts, API reference).

## Example (target API for v0.1)

```csharp
#:package Isotope@0.1.0
using Isotope;

var p = new Params(args);
var config = p.Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "-c", config, "--no-restore"], ct), restore);
Target test    = new("test",    ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);

return await Build.Run(args, restore, compile, test);
```

```sh
dotnet run build.cs -- test --configuration Debug
```

## Development

```sh
dotnet build -c Release
dotnet test -c Release
# The test suite also runs as a Native AOT binary in CI:
dotnet publish tests/Isotope.Tests -c Release -o artifacts/aot-tests && ./artifacts/aot-tests/Isotope.Tests
```

Every change follows TDD with [TUnit](https://tunit.dev). CI runs on Linux, macOS and Windows, in JIT
and Native AOT. See [CLAUDE.md](CLAUDE.md) for the design rules.

## License

MIT
