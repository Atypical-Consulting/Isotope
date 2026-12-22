<!-- Generated from concepts.html by scripts/gen-llms.cs. Do not edit: edit the page, then run the script. -->

# Concepts

Isotope keeps the good idea behind NUKE, a build written as a typed C# program, and drops what made NUKE hard to keep alive: a huge generated surface, reflection, static state and exceptions as control flow.

## Targets and dependencies

A target is a plain C# record. It has a name, a function that does the work and returns a `Step`, and the targets it depends on:

```csharp title="C#"
public sealed record Target(string Name, Func<CancellationToken, Task<Step>> Run, params IReadOnlyList<Target> DependsOn);
```

Dependencies are references to other `Target` values, not strings. A typo is a compile error, and renaming a target is an ordinary refactoring. The target keeps its own read-only copy of them, so a target can only depend on targets that already exist: a dependency cycle cannot be built. There is no registry and nothing is discovered while the build runs: the targets you pass to the planner, and everything they depend on, are the build.

```csharp title="C#"
Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore"], ct), restore);
```

Target names must be unique, ignoring case, because they are what you type on the command line. A target reached through several paths (a diamond) is still planned once, by reference.

## A build as a class

The same targets can be written as methods of a class. This is the shorter form: each name is written once, and no target needs a lambda.

```csharp title="Example: build.cs"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    string Configuration => Option("Release");   // --configuration

    [Target]
    Cmd Restore() => new("dotnet", "restore");

    [Target, After(nameof(Restore))]
    Cmd Compile() => new("dotnet", "build", "--no-restore", "-c", Configuration);

    [Target, After(nameof(Compile))]
    Cmd Test() => new("dotnet", "test", "--no-build", "-c", Configuration);
}
```

While this compiles, a source generator in the `Isotope` package reads the attributes and writes the ordinary `Target` list shown above, as C# code added to your class. So the planner, the executor and the rules on this page are the same for both forms. Because it happens at compile time, there is still no reflection, and the build still works as a Native AOT binary.

A target method returns a `Cmd` (a command to run), several in a `Cmd[]`, the result itself as a `Step` or a `Task<Step>`, or nothing (`Task` or `void`): it succeeds when it returns. Dependencies are names in `[After(nameof(...))]`, so a typo or a loop stops the build from compiling; `[RunsAfter(...)]` orders a target after another only when both run. The details are in the reference: [`IsotopeBuild`](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild), [`[Target]`](https://atypical-consulting.github.io/Isotope/api.html#target-attribute), [`[After]`](https://atypical-consulting.github.io/Isotope/api.html#after-attribute) and [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#cmd).

## Plan levels and parallelism

`Planner.Plan` walks the requested targets and their dependencies and groups them into **levels**. A target with no dependencies is on level 0. Any other target is one level above its deepest dependency. Two targets on the same level never depend on each other, so a whole level can run at once.

```csharp title="C#"
Target restore = new("restore", Done);
Target lint    = new("lint", Done);
Target compile = new("compile", Done, restore);
Target test    = new("test", Done, compile);
Target pack    = new("pack", Done, compile);
Target publish = new("publish", Done, test, pack);

// restore, lint / compile / test, pack / publish
var plan = Planner.Plan([publish, lint]);
```

Here `restore` and `lint` start together, `test` and `pack` start together once `compile` is done, and `publish` waits for both. The only limit on parallelism is the dependency graph you wrote.

Planning cannot throw on a bad graph. It returns a `PlanResult` union: an `ExecutionPlan`, or a `DuplicateTargetName`.

`Executor.Run` runs a plan level by level: every target of a level starts at once on the thread pool, and the next level starts when the whole level has finished. A target runs only if all its dependencies `Succeeded`. Otherwise it is reported `Skipped`, naming the dependency that did not succeed, and the independent targets keep running. With `publish` depending on `test` and `pack`, a failing `test` gives:

```text title="Output"
test: dotnet exited with 1
pack: ok in 0.4 s
publish: skipped, dependency 'test' did not succeed
```

## Failures are values

A build fails all the time, and for ordinary reasons: a test is red, a tool is missing, a step runs too long. Isotope treats those as results, not as exceptions. The work of a target returns a `Step`, a C# 15 `union`:

```csharp title="C#"
public union Step(Ok, Cancelled, ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter, CheckFailed);
```

Each case is a record with the data that case needs: `ToolFailed` has the tool, the exit code and the tail of its output, `ToolTimedOut` has how long it ran. You handle them with a `switch`, and the compiler checks that you named every case. Leave one out and you get warning CS8509, which a project with `TreatWarningsAsErrors` turns into a build error:

```csharp title="C#"
static string Describe(Step step) => step switch
{
    Ok => "ok",
    Cancelled => "cancelled",
    ToolFailed f => $"{f.Tool} exited with {f.ExitCode}: {f.OutputTail}",
    ToolTimedOut t => $"{t.Tool} was killed after {t.After.TotalSeconds}s",
    ToolNotFound n => $"{n.Tool} is not installed",
    MissingParameter p => $"--{p.Name} is required",
    CheckFailed c => c.Reason,
};
```

The executor reports each target as a `TargetOutcome`, a second flat union: `Succeeded` (with the duration), `Skipped` (with the reason), `Crashed`, and the failure cases of `Step` passed through as they are.

Exceptions are kept for bugs. A missing working directory passed to `Sh.Run` throws, because that is a mistake in the build script, not an outcome of the build. An exception thrown by a target's own code never escapes `Executor.Run`: it is reported as `Crashed`, holding the exception. The one exception is a cancellation: an `OperationCanceledException` thrown after the run's token was cancelled (or an `AggregateException` holding only such exceptions, as a blocking `.Wait()` throws) is reported `Cancelled`, because the target honoured the token rather than failed. And a helper several calls deep that cannot return its failed step throws it in a [`StepFailedException`](https://atypical-consulting.github.io/Isotope/api.html#stepfailedexception), which is reported as that step.

Two rules keep unions safe:

- **Unions stay flat.** A union nested inside another does not convert implicitly, so every case of a union is a record, never another union.
- **Never rely on `default(Step)`.** Its `Value` is `null`, and a `switch` with no null arm throws `SwitchExpressionException` at run time without any compiler warning. Always return a real case.

## No reflection, Native AOT

Isotope uses no reflection and no runtime code generation. The library is marked `IsAotCompatible`, a trim or AOT warning fails its build, and its test suite runs in CI both under the JIT and as a Native AOT binary, on Linux, macOS and Windows.

That rules out the convenient tricks: nothing scans attributes while the build runs, and no `[Parameter]` field is injected. The attributes of a [build class](https://atypical-consulting.github.io/Isotope/concepts.html#class) are read by the compiler, which turns them into plain C# before anything runs. The payoff is a build you can read top to bottom, that starts fast, and that cannot break when a trimmer removes something reflection needed.

There is no mutable static state either. Context such as the cancellation token is passed explicitly, so two builds in one process, or two tests, cannot step on each other.

## No tool wrappers

Isotope does not ship a typed wrapper per CLI. `Sh.Run` starts any tool with its arguments as a list:

```csharp title="C#"
Step step = await Sh.Run("dotnet", ["test", "--no-build", "-c", "Release"], ct);
```

The arguments go through `ProcessStartInfo.ArgumentList`, never through a command string, so spaces, quotes, backslashes and empty strings reach the tool unchanged on every OS. There is nothing to escape and no quoting bug to write. The tool's own documentation is the documentation: the flags you type are the flags it receives.

Wrappers look friendly, but every one of them has to follow every release of the tool it wraps. NUKE generated wrappers for 62 tools, and they made up 99k of its 139k lines.

There is one exception, kept small. Isotope is written for .NET, so the separate package `Isotope.DotNet` has six short calls for `dotnet`: restore, build, test, pack, publish and nuget push ([`DotNet`](https://atypical-consulting.github.io/Isotope/api.html#dotnet)). They are written by hand, take only the common options and pass the rest through `extra`. A test fails when someone adds a command or a parameter, so the package cannot grow unnoticed.

## One file, no bootstrap

A build is a single `build.cs` run with `dotnet run build.cs`, using the SDK's file-based apps. There is no `build.sh`, `build.ps1` or `build.cmd` to keep in sync, and no extra build project in your solution. The `#:package Isotope@0.6.0` directive at the top of the file brings in Isotope from NuGet.

## Isotope and NUKE

[NUKE](https://github.com/nuke-build/nuke) showed that a build belongs in C#. Its last release, 10.1.0, came out on 2 December 2025, and it has been unmaintained since. Isotope is a from-scratch successor in spirit, not a port: it shares no code and keeps a much smaller surface.

|  | NUKE | Isotope |
| --- | --- | --- |
| Size | 139k lines, 99k of them generated tool wrappers | A small core: targets, planner, process runner |
| Tools | Generated typed wrappers for 62 tools | No wrappers: `Sh.Run(tool, args)` with an argument list. Six short `dotnet` calls in a separate package |
| Targets | Properties on a build class, discovered by reflection | Methods of a build class, turned into plain `Target` records at compile time, or those records written by hand |
| Parameters | Attributes injected through reflection | Read explicitly where used, with `Option` or `Params` |
| Failures | Exceptions | `union` values the compiler makes you handle |
| State | Static state | No mutable static state |
| Native AOT | Relies on reflection, so no Native AOT | AOT-compatible; tests run as an AOT binary in CI |
| Parallelism | Targets run one after another | Independent targets share a plan level and run together |
| Entry point | Bootstrap scripts plus a build project | One file: `dotnet run build.cs` |
| Maintenance | One maintainer; last release 10.1.0 on 2 December 2025 | Every new public member needs an issue that justifies it |
