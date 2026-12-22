<!-- Generated from getting-started.html by scripts/gen-llms.cs. Do not edit: edit the page, then run the script. -->

# Get started

An Isotope build is one C# file at the root of your repository. You run it with `dotnet run build.cs`. There is no bootstrap script and no build project to maintain.

## Install the .NET 11 SDK

Isotope targets .NET 11 and uses C# 15 `union` types. Install the .NET 11 SDK from [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/11.0), then check the version:

```bash title="Shell"
dotnet --version
# 11.0.100 or later
```

File-based apps (`dotnet run file.cs` and the `#:` directives) ship with the SDK. Nothing else to install.

### Projects on an older .NET

Only `build.cs` needs the .NET 11 SDK. Your projects keep their target framework, such as `net10.0` or `net8.0`, and you do not edit your project files. Know four things before you start:

- **SDK 11 also builds your projects.** When `build.cs` calls `dotnet build`, `dotnet test` or `dotnet pack`, it uses that same SDK. Your tests still run on the older .NET runtime, so CI must install that too.
- **`global.json` must not choose an older SDK.** With SDK 10, a target that returns a `Step` does not build (`CS8652`: C# 15 unions are a preview there), and Isotope 0.5.0 or earlier does not restore (`NU1202`). Ask for `11.0.100` or later. To keep a 10.0 version in the file, set `"rollForward": "latestMajor"`. With any other `rollForward` value, SDK 10 is used if it is installed.
- **Built files can differ a little from an SDK 10 build.** The newer compiler changes the bytes of the `.dll` and `.pdb` files. `deps.json` can gain `localPath` entries, and some metadata in the `.nupkg` changes. This matters only if you compare release files byte for byte.
- **`build.cs` can run on .NET 10 too.** After version 0.5.0, the packages also target `net10.0`. Add `#:property TargetFramework=net10.0` and `#:property LangVersion=15.0` to `build.cs`. The SDK that builds it is still .NET 11.

On GitHub Actions, for projects and tests on `net10.0`:

```yaml title="GitHub Actions"
- uses: actions/setup-dotnet@v6
  with:
    dotnet-version: |
      10.0.x
      11.0.x
```

## Reference Isotope

Your build file names the package it uses on its first line, and the first `dotnet run` downloads it from nuget.org. [`Isotope.DotNet`](https://www.nuget.org/packages/Isotope.DotNet) is Isotope plus short `dotnet` calls:

```csharp title="build.cs"
#:package Isotope.DotNet@0.5.0
```

**This line needs version 0.3.0 or later.** If [0.3.0 is not on NuGet yet](https://www.nuget.org/packages/Isotope.DotNet), the line does not work: start [without a class](https://atypical-consulting.github.io/Isotope/getting-started.html#without-class) instead, which works with 0.2.0.

Working from a clone of Isotope, to try a change before it is released? Replace that line with `#:project <clone>/src/Isotope.DotNet/Isotope.DotNet.csproj`, and add [one more file](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild-project) for the class.

## Write build.cs

Create `build.cs` at the root of your repository, next to the solution file. Keep it out of any folder that holds a `.csproj`: the SDK would compile it into that project and refuse the `#:` directives.

```text title="Layout"
my-app/
  build.cs
  Hello.slnx
  src/Hello/Hello.csproj
  tests/Hello.Tests/Hello.Tests.csproj
```

Each method marked `[Target]` is a target, and `[After]` names what must succeed before it. The method returns a `Cmd`: a command to run, not started yet. `Option` reads `--configuration` from the command line, and `Run` does the rest. The class must be `partial`, because Isotope adds the list of targets to it while your build compiles.

```csharp title="build.cs"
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

    [Target, After(nameof(Compile))]
    Cmd Pack() => DotNet.Pack(configuration: Configuration, noBuild: true, output: "artifacts");

    [Target, After(nameof(Test), nameof(Pack))]
    Cmd Publish() => DotNet.Publish("src/Hello", Configuration, extra: ["--no-build"]);
}
```

`Run` reads the target names from `args`, plans them with their dependencies, runs them level by level (here `restore`, then `compile`, then `test` and `pack` together, then `publish`), prints one line per target (a failing tool gets its last output lines under it) and returns the exit code.

`DotNet` has [six commands](https://atypical-consulting.github.io/Isotope/api.html#dotnet): restore, build, test, pack, publish and nuget push. An option that has no parameter goes in `extra`, as `--no-build` does above. Any other tool is `new Cmd("npm", "ci")`, one string per argument. A target can also run several commands, or be a check of your own: see [`[Target]`](https://atypical-consulting.github.io/Isotope/api.html#target-attribute).

For a real build class, read [`build.cs`](https://github.com/Atypical-Consulting/Isotope/blob/dev/build.cs) at the root of the Isotope repository: Isotope builds, tests and packs itself with it, in CI on Linux, macOS and Windows and for every release. Its `TestAot` method runs two tools in a row: the AOT publish, then the test binary it produced.

### Without a class

The same build can be written with `Target` values, on the [`Isotope` package](https://www.nuget.org/packages/Isotope) alone. Each target is a record: a name, the work to do, and the targets it depends on. The work returns a `Step`, and `Sh.Run` starts a tool with an argument list and returns one. `Params` reads options from the command line, and `Build.Run` does the rest, as `Run` does above.

```csharp title="build.cs"
#:package Isotope@0.5.0
using Isotope;

var p = new Params(args);
var config = p.Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore", "-c", config], ct), restore);
Target test    = new("test",    ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);
Target pack    = new("pack",    ct => Sh.Run("dotnet", ["pack", "--no-build", "-c", config, "-o", "artifacts"], ct), compile);
Target publish = new("publish", ct => Sh.Run("dotnet", ["publish", "src/Hello", "--no-build", "-c", config], ct), test, pack);

return await Build.Run(args, restore, compile, test, pack, publish);
```

## Run it

With no target name, the build lists its targets and exits with `0`:

```bash title="Shell"
dotnet run build.cs
```

```text title="Output"
Targets:
  restore
  compile (depends on: restore)
  test (depends on: compile)
  pack (depends on: compile)
  publish (depends on: test, pack)
```

Name the targets after `--`, then the options. Each tool streams its own output as it runs, under a `> tool args` line naming the command, then the build prints one line per target:

```bash title="Shell"
dotnet run build.cs -- publish
dotnet run build.cs -- test --configuration Debug
```

```text title="Output"
OK     restore (0.3 s)
OK     compile (0.4 s)
OK     test (1.3 s)
OK     pack (0.3 s)
OK     publish (0.3 s)
```

Options can also come from the environment: `--configuration` falls back to `ISOTOPE_CONFIGURATION`, and a build class that overrides [`EnvironmentPrefix`](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild) with `""` reads `CONFIGURATION`. The first run compiles `build.cs`; later runs reuse the cached build until the file changes.

In CI every job starts cold, so that first run prints nothing while it restores and compiles `build.cs` and what it references: from a few seconds to a minute on GitHub-hosted runners, Windows being the slowest. Run `dotnet build build.cs` as its own step first so the cost shows up, timed, on its own line; the `dotnet run build.cs` step after it reuses the compiled app:

```yaml title="GitHub Actions"
- name: Compile build.cs
  run: dotnet build build.cs
- name: Build
  run: dotnet run build.cs -- test pack
```

When a target fails on GitHub Actions, the run's page and the pull request's checks show an error with the target's name and its `FAIL` or `CRASH` line, so you do not have to open the log to see which one it was. There is nothing to turn on. It needs a version newer than 0.2.0.

| Exit code | When |
| --- | --- |
| `0` | every target succeeded, or there were no arguments or only `--help` (the target list) |
| `1` | any target failed, was skipped, cancelled or crashed |
| `2` | options without a target name, an unknown target or a duplicate name; nothing runs |

## When a step fails

Nothing throws. When a test fails, `dotnet test` exits with a non-zero code and `Sh.Run` returns a `ToolFailed` value. The executor skips `publish`, because it depends on `test`, and still finishes `pack`, which does not. The build exits with `1`. Under the `FAIL` line come the tool's last 20 output lines, indented, so the cause stays with `test` even when `pack` wrote its own lines in between:

```text title="Output"
  Failed TestMethod1 [19 ms]
  Error Message:
   Assert.Fail failed. boom
...
OK     restore (0.3 s)
OK     compile (0.4 s)
FAIL   test: dotnet exited with code 1
      Failed TestMethod1 [19 ms]
    ...
    Test run summary: Failed!
OK     pack (0.4 s)
SKIP   publish: dependency 'test' did not succeed
```

A tool that is not installed gives `ToolNotFound`, a timeout gives `ToolTimedOut`, Ctrl+C gives `Cancelled` for the targets that had not started and for running ones that stop on the cancelled token (by returning `Cancelled` or throwing `OperationCanceledException`, bare or wrapped in an `AggregateException` by a blocking wait), and any other exception thrown by a target's own code is caught and reported as `Crashed`. A check your own target makes, such as a coverage gate, returns `CheckFailed` with its reason rather than pretending a tool failed. An unknown target name stops before anything runs, with the reason on standard error:

```text title="Output"
error: unknown target 'deploy' (run with no arguments to list them)
```

Read [Failures are values](https://atypical-consulting.github.io/Isotope/concepts.html#failures) for why, and [Executor.Run](https://atypical-consulting.github.io/Isotope/api.html#executor-run) to drive the plan yourself.
