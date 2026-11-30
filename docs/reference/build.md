# `Build.Run`

The entry point of a build program: resolves the target names in `args`, plans them with their
dependencies, runs them, prints the summary and returns the process exit code.

```csharp
public static Task<int> Run(string[] args, params Target[] targets);
```

## Rules

- **Target names** come from `args` as `Params` reads them (names first, options after). They match
  case-insensitively any target passed to `Run` or reachable through `DependsOn`.
- **No target named** prints the targets, dependencies first, and returns `0`:

  ```text
  Targets:
    restore
    compile (depends on: restore)
    test (depends on: compile)
  ```

- **Errors before running** print one `error:` line and return `2`, running nothing: an unknown
  target name, two targets with the same name, or a dependency cycle (`error: dependency cycle:
  a -> b -> a`).
- **The run** goes through `Executor.Run`, then `Reporter.Write` prints one line per target.
- **Ctrl+C** cancels the run: targets not yet started are reported `CANCEL`, running ones receive
  the cancelled token. A second Ctrl+C ends the process at once.

## Exit codes

| Code | When |
|---:|---|
| `0` | every target `Succeeded`, or no target was named |
| `1` | any other outcome (failed, skipped, cancelled, crashed) |
| `2` | unknown target, duplicate name, or dependency cycle |

## Example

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
dotnet run build.cs -- compile --configuration Debug
```

```text
...
OK     restore (4.5 s)
OK     compile (4.9 s)
```
