<!-- Generated from api.html by scripts/gen-llms.cs. Do not edit: edit the page, then run the script. -->

# API reference

Every public type and member on `dev`, all in the `Isotope` namespace except [`IsotopeMcp`](https://atypical-consulting.github.io/Isotope/api.html#isotopemcp-run). [`DotNet`](https://atypical-consulting.github.io/Isotope/api.html#dotnet) and `IsotopeMcp` each ship in a package of their own. Each example is a complete file-based app, checked with `dotnet run`; add `#:package Isotope@0.6.1` above it as in [Get started](https://atypical-consulting.github.io/Isotope/getting-started.html#reference) (for `IsotopeMcp`, `#:package Isotope.Mcp@0.6.1` instead, as [its section](https://atypical-consulting.github.io/Isotope/api.html#isotopemcp-run) says; for `DotNet`, `#:package Isotope.DotNet@0.6.1`, as [its section](https://atypical-consulting.github.io/Isotope/api.html#dotnet) says). A member added on `dev` since the latest release is not in that package yet: until the next one, reference a clone with `#:project <clone>/src/Isotope/Isotope.csproj` (for `DotNet`, `src/Isotope.DotNet/Isotope.DotNet.csproj`). A build class needs [one more file](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild-project) then.

## `Target`

```csharp
public sealed record Target(string Name, Func<CancellationToken, Task<Step>> Run, params IReadOnlyList<Target> DependsOn);

public Target(string Name, Func<CancellationToken, Step> Run, params IReadOnlyList<Target> DependsOn); // synchronous work

public IReadOnlyList<Target> RunsAfter { get; init; } // ordering only, empty by default
```

A named unit of build work and the targets it depends on. In a [build class](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild), you write methods instead and the generator makes these for you.

- `string Name`: What you call the target. Names must be unique within a plan, ignoring case (see [`DuplicateTargetName`](https://atypical-consulting.github.io/Isotope/api.html#duplicatetargetname)).
- `Func<CancellationToken, Task<Step>> Run`: The work. It receives the run's cancellation token and returns a [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step). Return a value for every expected failure; an exception is treated as a bug and reported as [`Crashed`](https://atypical-consulting.github.io/Isotope/api.html#crashed) by the executor, except a [`StepFailedException`](https://atypical-consulting.github.io/Isotope/api.html#stepfailedexception), reported as the step it carries. Honouring the token by throwing `OperationCanceledException` (for example through `Task.Delay(delay, ct)`) is fine: once the run is cancelled, that is reported as [`Cancelled`](https://atypical-consulting.github.io/Isotope/api.html#cancelled), and so is the `AggregateException` a blocking `.Wait()` wraps it in.
- `Target(string Name, Func<CancellationToken, Step> Run, ...)`: For work that has nothing to `await`: return the `Step` itself, with no `Task.FromResult`. The work runs when the target runs, not when it is built, and `Run` still returns a `Task<Step>`. Exceptions and cancellation follow the same rules. A call that fits both constructors, such as `ct => throw ...`, uses the first one.
- `IReadOnlyList<Target> DependsOn`: The targets that must succeed before this one runs. They are references, not names, so a typo does not compile. The target keeps a read-only copy, taken when it is built or set through `with`: changing the array you passed in afterwards changes nothing. So a target can only depend on targets that already exist, and no dependency cycle can be built. `null` throws `ArgumentNullException`. Each target holds its own list, which record equality compares by reference, so compare targets by reference rather than with `==`. Changed from earlier builds: `DependsOn` was the caller's own `Target[]`, a loop could be made by writing into that array, and `Planner.Plan` reported it as `DependencyCycle`. That type is gone from `PlanResult`; use `.Count` where you used `.Length`.
- `IReadOnlyList<Target> RunsAfter`: The targets this one waits for **when they are in the same run**, without depending on them: they are not added to a run because of this one, and their outcome does not matter, so a failed one still lets this one run. Use it for an order that only holds when both run: `clean` before `restore`, a coverage gate after the test targets it reads, two heavy targets that must not run at once. Set it with an object initializer or `with`; it is empty by default, and copied like `DependsOn`, so it cannot close a loop either. NUKE calls it `TryAfter`. In a build class, write [`[RunsAfter]`](https://atypical-consulting.github.io/Isotope/api.html#runsafter-attribute).

```csharp title="Example"
Target restore = new("restore", ct => Task.FromResult<Step>(new Ok()));
Target compile = new("compile", async ct =>
{
    await Task.Delay(100, ct);
    return new Ok();
}, restore);
Target stamp = new("stamp", ct => new Ok()); // synchronous

Console.WriteLine(compile.Name);              // compile
Console.WriteLine(compile.DependsOn[0].Name); // restore
Step step = await compile.Run(CancellationToken.None);
Console.WriteLine(step.Value);                // Ok { }
Console.WriteLine((await stamp.Run(default)).Value); // Ok { }

Target clean = new("clean", ct => new Ok());
Target fresh = new("fresh", ct => new Ok()) { RunsAfter = [clean] }; // after clean, when both run
```

## `Step`

```csharp
public union Step(Ok, Cancelled, ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter, CheckFailed);
```

What a target's work returns. A C# 15 union: a value of one of its seven case types. Assign a case directly (`Step s = new Ok();`) and match it with a `switch`; the compiler warns (CS8509) when a case is not handled. Never use `default(Step)`: its `Value` is `null`, and the executor reports it as `Crashed`.

```csharp title="Example"
Step failed = new ToolFailed("dotnet", 1, "Build FAILED.");
Console.WriteLine(Describe(failed)); // dotnet exited with 1: Build FAILED.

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

### `Ok`

```csharp
public sealed record Ok;
```

A step that completed successfully.

### `Cancelled`

```csharp
public sealed record Cancelled;
```

The work was cancelled before or while it ran. Also a case of [`TargetOutcome`](https://atypical-consulting.github.io/Isotope/api.html#targetoutcome).

### `ToolFailed`

```csharp
public sealed record ToolFailed(string Tool, int ExitCode, string OutputTail);
```

A tool exited with a non-zero code. `OutputTail` holds the end of its output; [`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run) keeps the last 20 lines, stdout and stderr interleaved as received, joined with `\n`.

### `ToolTimedOut`

```csharp
public sealed record ToolTimedOut(string Tool, TimeSpan After);
```

A tool ran longer than its timeout and was killed. `After` is the timeout it exceeded.

### `ToolNotFound`

```csharp
public sealed record ToolNotFound(string Tool);
```

A tool could not be started because its executable was not found.

### `MissingParameter`

```csharp
public sealed record MissingParameter(string Name);
```

A required parameter had no value. Return it from your own target when an input it needs is missing; for a command-line option, [`Params.Require`](https://atypical-consulting.github.io/Isotope/api.html#params-require) builds it for you.

```csharp title="Example: every case"
Step[] steps =
[
    new Ok(),
    new Cancelled(),
    new ToolFailed("dotnet", 1, "error CS1002: ; expected"),
    new ToolTimedOut("dotnet", TimeSpan.FromMinutes(10)),
    new ToolNotFound("docker"),
    new MissingParameter("api-key"),
    new CheckFailed("Coverage 92.85% is below the 95% threshold"),
];
foreach (var s in steps) Console.WriteLine(s.Value);
// Ok { }
// Cancelled { }
// ToolFailed { Tool = dotnet, ExitCode = 1, OutputTail = error CS1002: ; expected }
// ToolTimedOut { Tool = dotnet, After = 00:10:00 }
// ToolNotFound { Tool = docker }
// MissingParameter { Name = api-key }
// CheckFailed { Reason = Coverage 92.85% is below the 95% threshold }
```

### `CheckFailed`

```csharp
public sealed record CheckFailed(string Reason);
```

A check in the target's own code failed, and no tool exited: a coverage or size gate, a version or manifest consistency check, a parsed value out of range. `Reason` says what failed; [`Reporter.Write`](https://atypical-consulting.github.io/Isotope/api.html#reporter-write) prints it after the target's name. Return it instead of a `ToolFailed` with a made-up tool and exit code. [`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run) returns it too, when it refuses to start something.

```csharp title="Example"
Console.WriteLine(Gate(92.85, 95).Value);
// CheckFailed { Reason = Coverage 92.85% is below the 95% threshold }

static Step Gate(double percent, double threshold)
{
    if (percent < threshold)
        return new CheckFailed(FormattableString.Invariant($"Coverage {percent:F2}% is below the {threshold}% threshold"));
    return new Ok();
}
```

## `StepFailedException`

```csharp
public sealed class StepFailedException : Exception
{
    public StepFailedException(Step step);
    public Step Step { get; }
}
```

Ends a target with a failed [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step) from a helper several calls deep, which cannot return it through every caller. [`Executor.Run`](https://atypical-consulting.github.io/Isotope/api.html#executor-run) reports the step it carries (a `ToolFailed` as `ToolFailed`, not `Crashed`), whatever the target returns. Where the target itself sees the failure, return the step instead. `Ok` or `default(Step)` throws `ArgumentException`; the message is the step's text.

```csharp title="C#"
[Target]
async Task Deploy(CancellationToken ct)
{
    await Helm(["upgrade", "--install", "app", "chart/"], ct);
    await Helm(["test", "app"], ct);
}

static async Task Helm(IReadOnlyList<string> args, CancellationToken ct)
{
    var step = await Sh.Run("helm", args, ct);
    if (step.Value is not Ok)
        throw new StepFailedException(step);   // deploy: helm exited with code 1
}
```

## `Cmd`

```csharp
public sealed record Cmd(string Tool, params IReadOnlyList<string> Args);
```

A command that is described but not started. Return it from a [`[Target]`](https://atypical-consulting.github.io/Isotope/api.html#target-attribute) method, or pass it to [`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run-cmd).

- `string Tool`: The executable, looked up on `PATH`.
- `IReadOnlyList<string> Args`: Its arguments, each passed unchanged. One argument per string: `new("dotnet", "build", "-c", "Release")`, never `new("dotnet", "build -c Release")`. The command keeps a read-only copy of the list you pass, and `null` throws `ArgumentNullException`.

```csharp title="Example"
Cmd build = new("dotnet", "build", "-c", "Release");

Console.WriteLine(build.Tool);       // dotnet
Console.WriteLine(build.Args.Count); // 3
```

## `Sh.Run`

```csharp
public static Task<Step> Run(
    string tool,
    IReadOnlyList<string> args,
    CancellationToken ct = default,
    TimeSpan? timeout = null,
    string? workingDirectory = null,
    TextWriter? output = null,
    IReadOnlyDictionary<string, string?>? environment = null,
    TextWriter? errorOutput = null,
    bool? echo = null);
```

Starts an external tool and returns a [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step). It is the only way Isotope starts processes: there is no command string to quote. Only `dotnet` has shorter calls, in [`DotNet`](https://atypical-consulting.github.io/Isotope/api.html#dotnet). Member of the static class `Sh`, with two shorter forms that take a [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#sh-run-cmd).

- `tool`: The executable, looked up on `PATH`.
- `args`: The arguments, passed verbatim through `ProcessStartInfo.ArgumentList`.
- `ct`: Cancels the run; the whole process tree is killed.
- `timeout`: Optional limit; when it elapses the whole process tree is killed.
- `workingDirectory`: Optional; the current directory when `null`.
- `output`: Where each stdout line is written as it arrives; `Console.Out` when `null`.
- `environment`: Optional changes to the tool's environment, which is otherwise the build's: each entry sets a variable, and a `null` value removes one. The build's own environment never changes, so parallel targets cannot see each other's. Use it for a secret, which a command line would show to `ps` and to logs.
- `errorOutput`: Where each stderr line is written; `output` when `null`. Give it its own writer to read stdout alone, as when a target parses what `git` prints, or use [`Sh.Capture`](https://atypical-consulting.github.io/Isotope/api.html#sh-capture).
- `echo`: Writes `> tool arg1 arg2` to `output` before the tool starts, so a CI log says which command printed the lines under it (an empty argument or one with a space is shown in quotes). `null`, the default, echoes when `output` is the console, as for a [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#cmd) target, and not into a writer you pass, which gets only the tool's lines. The echo is not part of a failure's tail. Never pass a secret as an argument: the echo prints it, as `ps` shows it; give it through `environment`.

| Situation | Result |
| --- | --- |
| Exit code 0 | `Ok` |
| Non-zero exit code | `ToolFailed(Tool, ExitCode, OutputTail)` with the last 20 output lines |
| The executable cannot be found | `ToolNotFound(Tool)` |
| The tool is a Windows `.cmd` or `.bat`, and `cmd.exe` could misread an argument or its path, or cannot start in that folder | nothing starts; `CheckFailed(Reason)` |
| `timeout` elapses | the process tree is killed, then `ToolTimedOut(Tool, After)`, even if part of the tree cannot be killed |
| `ct` is cancelled, before or during the run | the process tree is killed (nothing starts if `ct` was already cancelled), then `Cancelled`, even if part of the tree cannot be killed |
| The tool exits just before `timeout` or `ct` fires | its own exit code decides: `Ok` or `ToolFailed` |
| `workingDirectory` does not exist | throws `DirectoryNotFoundException`: a bug in the build script, not an expected failure |

- **Arguments are passed verbatim.** Spaces, quotes, backslashes and empty strings reach the tool unchanged on Linux, macOS and Windows. The exception is a Windows `.cmd` or `.bat` (see Windows scripts below).
- **Stdin is closed**, so a tool waiting for input sees end-of-file instead of hanging.
- **Output is streamed** line by line. stdout and stderr are both read asynchronously, so a tool that writes a lot cannot deadlock, and lines are written under a lock on the writer, so concurrent runs that share a writer never interleave mid-line.
- **It returns once the tool exits.** A process the tool started can inherit its stdout and stderr and outlive it (MSBuild node reuse, the Roslyn compiler server, a daemon). `Sh.Run` waits for the tool itself, then keeps reading output for at most 2 seconds. After that it stops reading: a process that still writes to that output gets a broken pipe, and what it writes is lost. After a timeout or cancel kill, it waits at most those same 2 seconds.
- **Windows extensions.** A `tool` that is not found as given and does not end with a `PATHEXT` extension is tried with `.com` and `.exe`, in `PATHEXT` order: as a path when it has a folder part, otherwise in the current folder, then in each `PATH` folder. So `Path.Combine("artifacts", "app")` finds `app.exe`, with no OS branch in the build. If none matches, `.bat` and `.cmd` are tried, in `PATHEXT` order too: as a path when it has a folder part, otherwise in each `PATH` folder, never in the current folder. So `npm` finds `npm.cmd`.
- **Windows scripts.** A `.cmd` or `.bat` runs through `cmd.exe`, which reads the arguments again with its own rules. If it could misread one, nothing starts and the result is `CheckFailed`, even for a script that does not exist. The reason gives the argument's position, never its text.
- **A script named without its extension** (`npm`, or the path `tools/gradlew`) takes only ASCII letters, digits, spaces and `+ - . / : @ \ _ ~`. An argument may not be empty or end with `\`. Write `"--registry", url` as two arguments, not `--registry=url`.
- **A script named in full** (`gradlew.bat`) takes anything except `" & | < > ^ % ! ( )` and control characters such as a line break. So `-Pversion=1.2` works. A script that reads `%1` still sees `a=b`, `a,b` and `a;b` as two arguments, as in a terminal. A name such as `npm.cmd` is looked up in the absolute `PATH` folders only, never in the current folder or `workingDirectory`. Write `./gradlew.bat` for a script in the current folder. A path such as `tools/x.cmd` starts from the current folder of the build, as `tools/x` does, even when you set `workingDirectory`. The commands a script runs itself can still be found in `workingDirectory`.
- **The path of a script** may not hold `" ^ % !` or a control character, however it is named. Once the script is found, the check covers its full path, so the current folder too when the path is relative.
- **A script never starts in a network folder** (`\\server\share`, or any other folder that starts with `\\`), however it is named: `cmd.exe` would move to `C:\Windows` and run it there. The result is `CheckFailed`. A script stored on a network folder is fine when `workingDirectory` is a local one.
- **Limits.** Output is streamed, not returned; only the 20-line tail of a failed run is kept. [`Sh.Capture`](https://atypical-consulting.github.io/Isotope/api.html#sh-capture) returns stdout.

```csharp title="Example"
using var cts = new CancellationTokenSource();
var ct = cts.Token;

Step step = await Sh.Run("dotnet", ["--version"], ct, timeout: TimeSpan.FromMinutes(1));

Console.WriteLine(step switch
{
    Ok => "done",
    Cancelled => "cancelled",
    ToolFailed failed => $"{failed.Tool} exited with {failed.ExitCode}:\n{failed.OutputTail}",
    ToolTimedOut timedOut => $"{timedOut.Tool} ran longer than {timedOut.After}",
    ToolNotFound notFound => $"{notFound.Tool} is not installed",
    MissingParameter missing => $"--{missing.Name} is required",
    CheckFailed check => check.Reason,
});

// Capture the output instead of printing it.
var log = new StringWriter();
Step quiet = await Sh.Run("git", ["log", "-1", "--format=%s"], ct, workingDirectory: "../Isotope", output: log);

// stdout alone, stderr printed; a secret in the environment, not on the command line.
var changed = new StringWriter();
Step diff = await Sh.Run("git", ["diff", "--name-only", "HEAD~1"], ct, output: changed, errorOutput: Console.Error);
Step migrate = await Sh.Run("dotnet", ["run", "--project", "tools/Migrate"], ct,
    environment: new Dictionary<string, string?> { ["MIGRATE_CONNECTION"] = Environment.GetEnvironmentVariable("DB") });
```

### `Sh.Run` with a `Cmd`

```csharp
public static Task<Step> Run(Cmd command, CancellationToken ct = default);
public static Task<Step> Run(IReadOnlyList<Cmd> commands, CancellationToken ct = default);
```

Run one [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#cmd), or several. One works as above, without `timeout`, `workingDirectory` and `output`: use the longer form when you need them. Several run one after the other, and the first that does not return `Ok` stops them and is the result. An empty list returns `CheckFailed("no command to run")`: a file pattern that matched nothing must not pass for success.

```csharp title="Example"
Step one = await Sh.Run(new Cmd("dotnet", "--version"));

Step several = await Sh.Run([new Cmd("dotnet", "restore"), new Cmd("dotnet", "build", "--no-restore")]);

Step none = await Sh.Run([]);
Console.WriteLine(none.Value); // CheckFailed { Reason = no command to run }
```

### `Sh.Capture`

```csharp
public static Task<(Step Step, IReadOnlyList<string> Lines)> Capture(
    string tool,
    IReadOnlyList<string> args,
    CancellationToken ct = default,
    TimeSpan? timeout = null,
    string? workingDirectory = null,
    IReadOnlyDictionary<string, string?>? environment = null,
    TextWriter? errorOutput = null);
```

Runs a tool as [`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run) does, with no echo, and returns what it printed on stdout: one string per line, blank lines dropped. Stderr goes to `errorOutput`, `Console.Error` by default, never into the lines. The step is returned as it is, so a non-zero exit is a `ToolFailed` whose `ExitCode` you read, not a failed target: `git describe --exact-match` exits 128 on an untagged commit.

```csharp title="Example"
var (step, lines) = await Sh.Capture("git", ["describe", "--tags", "--exact-match"]);
var tag = step.Value is Ok ? lines[0] : null;              // null: no tag on HEAD

var (_, head) = await Sh.Capture("git", ["rev-parse", "--short", "HEAD"]);
Console.WriteLine(tag ?? head.FirstOrDefault());
```

## `Planner.Plan`

```csharp
public static PlanResult Plan(IReadOnlyList<Target> requested);
```

Plans the requested targets and all their transitive dependencies. Member of the static class `Planner`.

- A target with no dependencies is on level 0; any other target is one level above its deepest dependency. Targets of the same level never depend on each other.
- A target is also one level above every target of its [`RunsAfter`](https://atypical-consulting.github.io/Isotope/api.html#target) that is in the plan. A `RunsAfter` target that is not requested, and that no planned target depends on, is not planned.
- Targets are identified by reference: a target reached through several paths, or requested twice, is planned once.
- Within a level, targets keep the order in which the walk finished them (dependencies first, in the order you listed them).
- An empty list gives an `ExecutionPlan` with no levels.
- It never throws for a bad graph: two different targets with the same name give [`DuplicateTargetName`](https://atypical-consulting.github.io/Isotope/api.html#duplicatetargetname). A loop cannot be built (see [`Target.DependsOn`](https://atypical-consulting.github.io/Isotope/api.html#target)).

```csharp title="Example"
Target restore = new("restore", Done);
Target lint    = new("lint", Done);
Target compile = new("compile", Done, restore);
Target test    = new("test", Done, compile);
Target pack    = new("pack", Done, compile);
Target publish = new("publish", Done, test, pack);

var text = Planner.Plan([publish, lint]) switch
{
    ExecutionPlan plan => string.Join(" / ", plan.Levels.Select(level => string.Join(", ", level.Select(t => t.Name)))),
    DuplicateTargetName duplicate => "duplicate name: " + duplicate.Name,
};
Console.WriteLine(text); // restore, lint / compile / test, pack / publish

static Task<Step> Done(CancellationToken ct) => Task.FromResult<Step>(new Ok());
```

## `PlanResult`

```csharp
public union PlanResult(ExecutionPlan, DuplicateTargetName);
```

What planning returns: a plan, or the reason there is none.

### `ExecutionPlan`

```csharp
public sealed record ExecutionPlan(IReadOnlyList<IReadOnlyList<Target>> Levels);
```

Targets grouped into levels; every target of a level may run concurrently. Pass it to [`Executor.Run`](https://atypical-consulting.github.io/Isotope/api.html#executor-run). Build plans with `Planner.Plan`: the executor trusts the shape of the plan it is given.

### `DuplicateTargetName`

```csharp
public sealed record DuplicateTargetName(string Name);
```

Two different targets share a name. Names are compared ignoring case, because they are what you type on the command line. `Name` is the second one found.

```csharp title="Example"
Target one = new("Compile", Done);
Target two = new("compile", Done);

if (Planner.Plan([one, two]) is { Value: DuplicateTargetName duplicate })
    Console.WriteLine(duplicate.Name); // compile

static Task<Step> Done(CancellationToken ct) => Task.FromResult<Step>(new Ok());
```

## `Executor.Run`

```csharp
public static Task<IReadOnlyList<TargetReport>> Run(ExecutionPlan plan, CancellationToken ct = default);
```

Runs a plan and returns one [`TargetReport`](https://atypical-consulting.github.io/Isotope/api.html#targetreport) per target. It never throws for an expected failure: every way a target can end is a case of [`TargetOutcome`](https://atypical-consulting.github.io/Isotope/api.html#targetoutcome). Member of the static class `Executor`.

- **Level by level.** Every target of a level starts at once, each on the thread pool; the next level starts when the whole level has finished.
- **Dependencies must succeed.** A target runs only if every dependency ended `Succeeded`. Otherwise it is `Skipped("dependency '<name>' did not succeed")`, naming its first such dependency. Independent targets keep running after a failure elsewhere.
- **Step results pass through.** `Ok` becomes `Succeeded` with the action's duration; `Cancelled`, `ToolFailed`, `ToolTimedOut`, `ToolNotFound`, `MissingParameter` and `CheckFailed` are reported as they are.
- **Exceptions become `Crashed`.** An exception thrown by a target's work, synchronously or from its task, is reported as `Crashed` holding that exception. It never escapes `Executor.Run`. So does a `default(Step)`. The exceptions are a cancellation, below, and a [`StepFailedException`](https://atypical-consulting.github.io/Isotope/api.html#stepfailedexception), reported as the step it carries.
- **Cancellation.** Once `ct` is cancelled, targets not yet started are reported `Cancelled`. Running targets receive `ct` and decide for themselves: one that returns `Cancelled`, or throws `OperationCanceledException` (or a subclass such as `TaskCanceledException`) while `ct` is cancelled, is reported `Cancelled`. So is an `AggregateException` holding at least one `OperationCanceledException` and nothing else (nested aggregates are flattened), which is how a blocking wait (`.Wait()`, `.Result`) surfaces the same cancellation; one that also holds another exception stays `Crashed`. An `OperationCanceledException` thrown while `ct` is not cancelled, such as the action's own timeout, is still `Crashed`.
- **Plan order.** Reports come back in plan order, level by level.

```csharp title="Example"
Target restore = new("restore", ct => Task.FromResult<Step>(new Ok()));
Target compile = new("compile", ct => Task.FromResult<Step>(new ToolFailed("dotnet", 1, "error CS1002")), restore);
Target test    = new("test",    ct => Task.FromResult<Step>(new Ok()), compile);
Target lint    = new("lint",    ct => Task.FromResult<Step>(new Ok()));

if (Planner.Plan([test, lint]).Value is not ExecutionPlan plan)
    return 1;

foreach (var report in await Executor.Run(plan))
{
    var line = report.Outcome switch
    {
        Succeeded s => $"ok in {s.Duration.TotalMilliseconds:F0} ms",
        Skipped s => $"skipped: {s.Reason}",
        Cancelled => "cancelled",
        Crashed c => $"crashed: {c.Error.Message}",
        ToolFailed f => $"{f.Tool} exited with {f.ExitCode}",
        ToolTimedOut t => $"{t.Tool} timed out after {t.After}",
        ToolNotFound n => $"{n.Tool} not found",
        MissingParameter m => $"missing parameter {m.Name}",
        CheckFailed c => $"check failed: {c.Reason}",
    };
    Console.WriteLine($"{report.Target.Name}: {line}");
}
return 0;
```

```text title="Output"
restore: ok in 1 ms
lint: ok in 1 ms
compile: dotnet exited with 1
test: skipped: dependency 'compile' did not succeed
```

## `TargetReport`

```csharp
public sealed record TargetReport(Target Target, TargetOutcome Outcome);
```

The outcome of one target in a run: the [`Target`](https://atypical-consulting.github.io/Isotope/api.html#target) itself and how it ended.

## `TargetOutcome`

```csharp
public union TargetOutcome(Succeeded, Skipped, Cancelled, Crashed,
                           ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter, CheckFailed);
```

How a target ended in a run. It reuses the failure cases of [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step) and adds three of its own. A `switch` without a discard arm makes any future case a compile-time warning until it is handled.

### `Succeeded`

```csharp
public sealed record Succeeded(TimeSpan Duration);
```

The target ran and its work returned `Ok`. `Duration` is how long the work took.

### `Skipped`

```csharp
public sealed record Skipped(string Reason);
```

The target did not run because a dependency did not succeed. `Reason` names that dependency.

### `Crashed`

```csharp
public sealed record Crashed(Exception Error);
```

The target's work threw an exception, or returned `default(Step)`. `Error` is the exception. A [`StepFailedException`](https://atypical-consulting.github.io/Isotope/api.html#stepfailedexception) is reported as its step instead. An `OperationCanceledException` thrown after the run's token was cancelled, or an `AggregateException` holding at least one such exception and nothing else, is reported `Cancelled` instead.

```csharp title="Example"
Target flaky = new("flaky", ct => throw new InvalidOperationException("bug in build.cs"));

if (Planner.Plan([flaky]).Value is ExecutionPlan plan)
{
    var reports = await Executor.Run(plan);
    if (reports[0].Outcome.Value is Crashed crashed)
        Console.WriteLine(crashed.Error.Message); // bug in build.cs
}
```

## `Reporter.Write`

```csharp
public static int Write(IReadOnlyList<TargetReport> reports, TextWriter output);
```

Writes one line per [`TargetReport`](https://atypical-consulting.github.io/Isotope/api.html#targetreport), plus the output tail under a `ToolFailed` line, and returns the process exit code: `0` when every outcome is `Succeeded` (or there are no reports), otherwise `1`. [`Build.Run`](https://atypical-consulting.github.io/Isotope/api.html#build-run) calls it after a run; call it yourself when you drive `Planner` and `Executor` directly. Member of the static class `Reporter`.

Labels are ASCII, so no console encoding can garble them. One line shape per `TargetOutcome` case:

| Outcome | Line |
| --- | --- |
| `Succeeded` | `OK compile (4.9 s)` |
| `Skipped` | `SKIP test: dependency 'compile' did not succeed` |
| `Cancelled` | `CANCEL test` |
| `Crashed` | `CRASH test: InvalidOperationException: boom` |
| `ToolFailed` | `FAIL compile: dotnet exited with code 1`, then its `OutputTail` lines, indented |
| `ToolTimedOut` | `FAIL test: dotnet timed out after 90 s` |
| `ToolNotFound` | `FAIL pack: nuget not found` |
| `MissingParameter` | `FAIL push: missing parameter 'api-key'` |
| `CheckFailed` | `FAIL coverage: Coverage 92.85% is below the 95% threshold` |

Under a `ToolFailed` line come the lines of its `OutputTail` (`Sh.Run` keeps the tool's last 20 output lines; a tail you build yourself is printed whole), indented by four spaces and written as the tool printed them, so the cause stays next to its target even when targets running in parallel interleaved their streamed output. A blank tail adds nothing. A multi-line exception message or check reason is joined onto one line.

```csharp title="Example"
Target compile = new("compile", ct => Task.FromResult<Step>(new ToolFailed("dotnet", 1, "error CS1002")));
Target test    = new("test",    ct => Task.FromResult<Step>(new Ok()), compile);
Target lint    = new("lint",    ct => Task.FromResult<Step>(new Ok()));

if (Planner.Plan([test, lint]).Value is not ExecutionPlan plan)
    return 2;

return Reporter.Write(await Executor.Run(plan), Console.Out);
```

```text title="Output (exit code 1)"
FAIL   compile: dotnet exited with code 1
    error CS1002
OK     lint (0.0 s)
SKIP   test: dependency 'compile' did not succeed
```

## `Params`

```csharp
public sealed class Params
{
    public Params(IReadOnlyList<string> args, Func<string, string?>? environment = null);
    public IReadOnlyList<string> Targets { get; }
    public string EnvironmentPrefix { get; init; } = "ISOTOPE_";
    public string? Get(string name);
    public string Get(string name, string fallback);
    public MissingParameter? Require(string name, out string value);
}
```

Target names and options read from the command line, with an environment-variable fallback. No attributes and no reflection: a value is read where it is used. In a [build class](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild), `Option` and `Require` read the same options for you.

- `Params(args, environment)`: Parses `args`. `environment` reads an environment variable; it defaults to `Environment.GetEnvironmentVariable`. Pass your own, for example in a test: it is asked for one name, the upper-case one with `_` for `-` (`ISOTOPE_NUGET_API_KEY`).
- `Targets`: Target names, in command-line order.
- `EnvironmentPrefix`: What the name of an option's environment variable starts with: `ISOTOPE_` by default. Set it to `""`, in an object initializer, to read the variables CI and deploy scripts already set: `GITHUB_TOKEN`, `BAMBOO_HOST`. `null` throws `ArgumentNullException`.
- `Get(name)`: The option `--name`, else its environment variable, else `null`. The variable is `EnvironmentPrefix` then the name, compared ignoring case, `-` and `_`: `nuget-api-key` reads `ISOTOPE_NUGET_API_KEY`, and with the prefix `""`, `git-hub-token` reads `GITHUB_TOKEN` or `GitHub_Token`. When two variables match, the first in ordinal order wins. A variable that is set but empty counts as unset.
- `Get(name, fallback)`: The same, returning `fallback` when there is no value.
- `Require(name, out value)`: Reads an option the target cannot run without. If it has a value, sets `value` and returns `null`. If not, returns a [`MissingParameter`](https://atypical-consulting.github.io/Isotope/api.html#missingparameter) step for your target to return, and `value` is empty. See [the rules](https://atypical-consulting.github.io/Isotope/api.html#params-require).

| Token | Meaning |
| --- | --- |
| `test` | a target name |
| `--configuration Debug` | option `configuration` = `Debug` |
| `--configuration=Debug` | the same |
| `--verbose` | option `verbose` = `"true"` (a bare flag, or one followed by another `--` token); [`Require`](https://atypical-consulting.github.io/Isotope/api.html#params-require) reads it as missing |
| `--` | ends options: every later token is a target name, even one that starts with `--` |

`--name` takes the next token as its value unless that token starts with `--`, so `--verbose test` reads `test` as the value of `verbose`: put target names first. A bare `--` ends options, so `--configuration Debug -- test` runs `test` (this is the second `--` when you type it after `dotnet run build.cs --`, since `dotnet run` strips the first one). Option names ignore case; when an option repeats, the last value wins. Values are strings: parse them where you use them.

```csharp title="Example"
var p = new Params(["test", "pack", "--configuration", "Debug", "--verbose"],
                   environment: name => name == "ISOTOPE_NUGET_API_KEY" ? "secret" : null);

Console.WriteLine(string.Join(", ", p.Targets));  // test, pack
Console.WriteLine(p.Get("configuration"));         // Debug
Console.WriteLine(p.Get("verbose"));               // true
Console.WriteLine(p.Get("nuget-api-key"));         // secret (from ISOTOPE_NUGET_API_KEY)
Console.WriteLine(p.Get("output", "artifacts"));   // artifacts
```

### `Params.Require`

Use it for an option a target cannot run without. If the option is missing, it gives you the step to return:

```csharp title="Example"
var p = new Params(args);

Target stamp = new("stamp", async ct =>
{
    if (p.Require("version", out var version) is { } missing) return missing;
    return await Sh.Run("git", ["tag", $"v{version}"], ct);
});

return await Build.Run(args, stamp);
```

Run without a version, the target fails and no tag is made:

```text title="Output"
FAIL   stamp: missing parameter 'version'
```

A required option needs a value, so `Require` is stricter than `Get`:

| Command line | `ISOTOPE_VERSION` | `Require("version", …)` | `Get("version")` |
| --- | --- | --- | --- |
| `--version 1.2.3` | any | `1.2.3` | `1.2.3` |
| `--version true` | any | `true` | `true` |
| `--version` (bare) | any | missing | `true` |
| `--version ""` or `--version=` | any | missing | an empty string |
| no `--version` | `4.5.6` | `4.5.6` | `4.5.6` |
| no `--version` | unset or empty | missing | `null` |

Once `--version` is on the command line, `Require` never falls back to the variable: an empty CI output fails the target instead of picking another value. Only an empty value is missing: a value made of spaces is kept. In a CI script, quote the value (`--version "$VERSION"`). Unquoted and empty, it disappears, and the next token is read as the version unless it starts with `--`.

## `Build.Run`

```csharp
public static Task<int> Run(string[] args, params Target[] targets);
```

The entry point of a build program: resolves the target names in `args`, plans them with their dependencies, runs them with [`Executor.Run`](https://atypical-consulting.github.io/Isotope/api.html#executor-run), prints the summary with [`Reporter.Write`](https://atypical-consulting.github.io/Isotope/api.html#reporter-write) and returns the process exit code. Member of the static class `Build`.

- **Target names** come from `args` as `Params` reads them (names first, options after, and everything after a bare `--`). They match, ignoring case, any target passed to `Run` or reachable through `DependsOn`. A name that matches none is also tried without its dashes, so the method name of a [build class](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild) works as written in C#: `DeployServer` and `deployserver` name `deploy-server`, as they did in NUKE. When that gives several targets, the name is refused: write one in full.
- **`--skip a,b`** plans the named targets without running them: each reports `SKIP a: --skip`, counts as succeeded for the targets after it, and does not fail the run. The dependencies only a skipped target needs are not planned at all: `deploy --skip docker-build` deploys the images already built, without building the solution again. The names follow the rules above and are separated by commas. So `--skip` is an option of every build: a build of its own does not read it.
- **No arguments**, or only `--help`, prints the targets, dependencies first, and returns `0`.
- **Output**: the target list and the summary lines go to standard output, `error:` lines to standard error.
- **On GitHub Actions** (the environment variable `GITHUB_ACTIONS` is `true`), the summary is followed by one `::error` line on standard output per target that failed or crashed, and GitHub shows it as an error on the run's page: `::error title=test::FAIL test: dotnet exited with code 1`. A skipped target, or one cancelled with the whole run, gets none: it is not the cause, and GitHub shows at most 10 errors per step. A target that cancelled itself gets one. GitHub obeys an order such as `::warning::text` when a tool prints it, so the summary shows its copy as plain text, and GitHub does not obey it twice: a line that starts with `::`, after any white space, gets `|` in front, and `##[` becomes `##[\`. An `add-mask` order stays an order, so a secret it hides stays hidden. The text of an order GitHub does not print, such as `::debug::`, is visible in the summary. Anywhere else `Build.Run` adds nothing, and `Reporter.Write` never does.
- **Errors before running** print one `error:` line to standard error and return `2`, running nothing: an unknown target name, two targets with the same name, or options with no target name (which also prints the target list, to standard output). With output redirected, as in `dotnet run build.cs -- deploy > build.log`, the reason still reaches the terminal.
- **Ctrl+C** cancels the run: targets not yet started are reported `CANCEL`, running ones receive the cancelled token. A second Ctrl+C ends the process at once.

| Exit code | When |
| --- | --- |
| `0` | every target `Succeeded` or was named in `--skip`, or there were no arguments or only `--help` (target list) |
| `1` | any other outcome: failed, skipped because a dependency did not succeed, cancelled, crashed |
| `2` | options without a target, an unknown or ambiguous target name (in `--skip` too), or duplicate name |

```csharp title="Example"
var p = new Params(args);
var config = p.Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "-c", config, "--no-restore"], ct), restore);
Target test    = new("test",    ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);

return await Build.Run(args, restore, compile, test);
```

```bash title="Shell"
dotnet run build.cs                              # lists the targets
dotnet run build.cs -- test --configuration Debug
dotnet run build.cs -- Test --skip Restore           # test without restoring: compile, then test
```

## `IsotopeBuild`

```csharp
public abstract class IsotopeBuild(string[] args)
{
    public IReadOnlyList<string> Args { get; }
    public IReadOnlyList<Target> Targets { get; }
    public Task<int> Run();
    protected abstract IReadOnlyList<Target> Declare();
    protected virtual string EnvironmentPrefix => "ISOTOPE_";
    protected string Option(string fallback, [CallerMemberName] string name = "");
    protected bool Flag([CallerMemberName] string name = "");
    protected MissingParameter? Require(string name, out string value);
}
```

A build written as a class. Each method marked [`[Target]`](https://atypical-consulting.github.io/Isotope/api.html#target-attribute) is a target, and [`[After]`](https://atypical-consulting.github.io/Isotope/api.html#after-attribute) says what must succeed first. The class must be `partial`: while your build compiles, a source generator inside the `Isotope` package writes the other half of it. Nothing is looked up by reflection, so it also works as a Native AOT binary.

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    string Configuration => Option("Release");                   // --configuration

    [Target]
    Cmd Restore() => new("dotnet", "restore");

    [Target, After(nameof(Restore))]
    Cmd Compile() => new("dotnet", "build", "--no-restore", "-c", Configuration);

    [Target, After(nameof(Compile))]
    Cmd[] Pack() =>                                              // one after the other
    [
        new("dotnet", "pack", "src/Hello", "--no-build", "-c", Configuration),
        new("dotnet", "pack", "src/Hello.Cli", "--no-build", "-c", Configuration),
    ];

    [Target, After(nameof(Compile))]
    Step CheckReadme() =>                                        // check-readme, plain C#
        File.Exists("README.md") ? new Ok() : new CheckFailed("README.md is missing");
}
```

```bash title="Shell"
dotnet run build.cs                              # lists the targets
dotnet run build.cs -- pack --configuration Debug
```

```text title="Output of the first command"
Targets:
  restore
  compile (depends on: restore)
  pack (depends on: compile)
  check-readme (depends on: compile)
```

- `IsotopeBuild(args)`: Takes the program's arguments: target names, then options, as [`Params`](https://atypical-consulting.github.io/Isotope/api.html#params) reads them. `null` throws `ArgumentNullException`.
- `Args`: The program's arguments.
- `Targets`: The targets of the class: in the order you wrote them, except that a dependency comes before what needs it. Reading this runs no target, and it is always the same list. Use it where a list of [`Target`](https://atypical-consulting.github.io/Isotope/api.html#target) is expected. To serve the build to an agent, see [`IsotopeMcp.Run`](https://atypical-consulting.github.io/Isotope/api.html#isotopemcp-run).
- `Run()`: Runs the targets named in `Args`, exactly as [`Build.Run`](https://atypical-consulting.github.io/Isotope/api.html#build-run) does: same output, same exit codes, same Ctrl+C.
- `Option(fallback)`: Reads the option named after the property that calls it. In the example, `Configuration` reads `--configuration`, else the environment variable `ISOTOPE_CONFIGURATION`, else gives `Release`. `ApiKey` would read `--api-key`. Anywhere other than in a property, give the name yourself: `Option("Release", "configuration")`.
- `Flag()`: Reads a switch named after the property that calls it, where `Option` looks. `bool DryRun => Flag();` is on for `--dry-run` alone, `--dry-run true` or a variable that is set; off when there is none or its value is `false`, in any case.
- `EnvironmentPrefix`: What the environment variable of an option starts with, as [`Params.EnvironmentPrefix`](https://atypical-consulting.github.io/Isotope/api.html#params): `ISOTOPE_` by default. Override it with `""` and a `GitHubToken` property reads `--git-hub-token`, else `GITHUB_TOKEN`: names are compared ignoring case and `_`. With no prefix, a property named like a system variable (`Path`, `Home`) reads that variable.
- `Require(name, out value)`: Reads an option the target cannot run without, with [the rules of `Params.Require`](https://atypical-consulting.github.io/Isotope/api.html#params-require). Write the name as on the command line. See [Required options](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild-required).
- `Declare()`: Written by the generator. You neither write nor call it.

- **The class** derives directly from `IsotopeBuild` and is `partial`. It may be in a namespace. It is not nested in another type, generic, abstract or `file`-local, and no class can derive from it: the generator makes it `sealed` (a class with targets that tries is an [ISO005](https://atypical-consulting.github.io/Isotope/api.html#iso005)).
- **One build per class.** A program may hold several build classes; each one has its own targets.
- **Do not name a target** `Run`, `Targets`, `Args` or `Declare`: `IsotopeBuild` already uses these names, and the compiler warns you or refuses.
- **A mistake is a compile error** at the place to fix: see [Build class errors](https://atypical-consulting.github.io/Isotope/api.html#build-errors).
- **Error CS0534**, *does not implement inherited abstract member 'IsotopeBuild.Declare()'*, means the generator wrote nothing for the class. Either the class has no target yet, or the generator did not run (see [With `#:project`](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild-project)). It can also come with [ISO005](https://atypical-consulting.github.io/Isotope/api.html#iso005): fix that one first.
- **Strict analyzers** (`AnalysisLevel` set to `latest-recommended`) may ask to make a target `static` (CA1822). That works. To keep the short form, silence it with `#:property NoWarn=CA1822`.

### Required options

Ask for the option inside a target that returns a [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step). Without it, the target fails before it starts anything:

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    async Task<Step> Push(CancellationToken ct)
    {
        if (Require("api-key", out var key) is { } missing) return missing;
        return await Sh.Run(new Cmd("dotnet", "nuget", "push", "a.nupkg", "--api-key", key), ct);
    }
}
```

```text title="Output"
FAIL   push: missing parameter 'api-key'
```

A build ported from NUKE keeps the variables its CI already sets:

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    protected override string EnvironmentPrefix => "";

    string GitHubToken => Option("");   // --git-hub-token, else GITHUB_TOKEN
    bool DryRun => Flag();               // --dry-run, else DRY_RUN

    [Target]
    Step Release() => GitHubToken.Length == 0 && !DryRun ? new MissingParameter("git-hub-token") : new Ok();
}
```

### With `#:project`

`#:package` brings the generator along. `#:project` does not, so a build that references a clone of Isotope needs this file next to it. Replace `<clone>` with the path of your clone:

```text title="Directory.Build.targets"
<Project>
  <ItemGroup Condition="'$(FileBasedProgram)' == 'true'">
    <ProjectReference Include="<clone>/src/Isotope.Generator/Isotope.Generator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
```

The condition keeps the file away from the ordinary projects in the same folder tree.

## `[Target]`

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class TargetAttribute : Attribute;
```

Makes a method of an [`IsotopeBuild`](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild) class a target. The method takes nothing, or one `CancellationToken`: the run's token, cancelled by Ctrl+C. It may be `private`, `public` or `static`. What it returns decides what the target does:

| Returns | The target |
| --- | --- |
| [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#cmd) | runs that command |
| `Cmd[]` | runs the commands one after the other and stops at the first that fails; an empty array fails with `no command to run` |
| [`Step`](https://atypical-consulting.github.io/Isotope/api.html#step) | is done when the method returns; the step is its result |
| `Task<Step>` | is done when the task is; the step is its result |
| `Task` | succeeds when the task completes |
| `void` | succeeds when the method returns; not `async void` |

The method runs only when its target does. An exception it throws is reported as [`Crashed`](https://atypical-consulting.github.io/Isotope/api.html#crashed), as for any target, and a [`StepFailedException`](https://atypical-consulting.github.io/Isotope/api.html#stepfailedexception) as the step it carries: that is how a `Task` or `void` target fails.

The target's name is the method's name in lower case, with a dash between words. An acronym stays in one piece, and an underscore stays an underscore:

| Method | Target |
| --- | --- |
| `Restore` | `restore` |
| `CheckCoverage` | `check-coverage` |
| `TestAOT` | `test-aot` |
| `HTTPServer` | `http-server` |
| `Pack_Core` | `pack_core` |

## `[After]`

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class AfterAttribute(params string[] targets) : Attribute
{
    public IReadOnlyList<string> Targets { get; }
}
```

Names the targets that must succeed before this one runs, by method name. Write them with `nameof`: the editor completes them, a rename follows, and a typo does not compile.

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Test() => new("dotnet", "test");

    [Target]
    Cmd Pack() => new("dotnet", "pack");

    [Target, After(nameof(Test), nameof(Pack))]
    Cmd Publish() => new("dotnet", "publish");
}
```

In a project that also uses TUnit, which has an `After` attribute of its own, write `[Isotope.After(...)]`.

## `[RunsAfter]`

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class RunsAfterAttribute(params string[] targets) : Attribute
{
    public IReadOnlyList<string> Targets { get; }
}
```

Names the targets this one waits for when they are in the same run, by method name, and fills [`Target.RunsAfter`](https://atypical-consulting.github.io/Isotope/api.html#target). Unlike [`[After]`](https://atypical-consulting.github.io/Isotope/api.html#after-attribute), it adds nothing to a run and ignores their outcome. The names follow the same rules: a typo is an [`ISO001`](https://atypical-consulting.github.io/Isotope/api.html#iso001), and a loop through `[After]` and `[RunsAfter]` together an [`ISO002`](https://atypical-consulting.github.io/Isotope/api.html#iso002). A name in both attributes is a dependency.

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Clean() => new("git", "clean", "-xdf", "artifacts");

    // `restore` alone does not clean; `clean restore` cleans first.
    [Target, RunsAfter(nameof(Clean))]
    Cmd Restore() => new("dotnet", "restore");

    [Target, After(nameof(Clean), nameof(Restore))]
    Cmd Ci() => new("dotnet", "build", "--no-restore");
}
```

## Build class errors

A mistake in a [build class](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild) stops the compilation, with an error at the place to fix. All the mistakes of a class are reported at once, and `NoWarn` does not hide them.

| Error | What is wrong | Where it is shown |
| --- | --- | --- |
| [`ISO001`](https://atypical-consulting.github.io/Isotope/api.html#iso001) | `[After]` or `[RunsAfter]` does not name a target of the class | the name in the attribute |
| [`ISO002`](https://atypical-consulting.github.io/Isotope/api.html#iso002) | targets wait for each other | the name in `[After]` or `[RunsAfter]` that closes the loop |
| [`ISO003`](https://atypical-consulting.github.io/Isotope/api.html#iso003) | the method cannot be a target | the method name |
| [`ISO004`](https://atypical-consulting.github.io/Isotope/api.html#iso004) | two targets have the same name | the second method name |
| [`ISO005`](https://atypical-consulting.github.io/Isotope/api.html#iso005) | the class cannot be a build | the class name |

In `dotnet build`, an error looks like this, with a link to its section here:

```text title="Output"
build.cs(12,20): error ISO001: 'Restor' is not a [Target] method of 'MyBuild'; the other targets are: Restore, Test
```

### ISO001: `[After]` or `[RunsAfter]` does not name a target

The name is misspelled, the method has no `[Target]`, it belongs to another class, or there is no name at all. Use `nameof` with a target of the same class. A name `nameof` cannot find is the compiler's own error CS0103.

```csharp title="C#"
[Target, After("Restor")]           // ISO001: it is Restore
Cmd Compile() => new("dotnet", "build");

[Target, After(nameof(Restore))]    // fixed
Cmd Compile() => new("dotnet", "build");
```

### ISO002: targets wait for each other

Each target must run after the other, so neither can start. The message shows the loop: `Compile -> Test -> Compile`. Remove one of these names from `[After]` or `[RunsAfter]`: the message names the attribute of the one that closes the loop. A target that names itself is a loop too.

```csharp title="C#"
[Target, After(nameof(Test))]       // fix: remove this After
Cmd Compile() => new("dotnet", "build");

[Target, After(nameof(Compile))]    // ISO002: Compile already waits for Test
Cmd Test() => new("dotnet", "test");
```

### ISO003: the method cannot be a target

A target is an ordinary method that returns `Cmd`, `Cmd[]`, `Step`, `Task<Step>`, `Task` or `void` (not `async void`), takes nothing or one `CancellationToken`, and is not generic. ISO003 is also reported for `[After]` or `[RunsAfter]` without `[Target]`, and for `[Target]` on something else, such as a local function: move it into the class.

```csharp title="C#"
[Target]
int Count() => 1;                   // ISO003: it returns int

[Target]
Step Count() => new Ok();           // fixed

[After(nameof(Compile))]
Cmd Pack() => new("dotnet", "pack"); // ISO003: write [Target, After(nameof(Compile))]
```

### ISO004: two targets have the same name

Two methods give the same [target name](https://atypical-consulting.github.io/Isotope/api.html#target-attribute): two overloads, or two names that differ only in their capitals. Rename one.

```csharp title="C#"
[Target]
Cmd TestAot() => new("dotnet", "test");

[Target]
Cmd TestAOT() => new("dotnet", "publish");    // ISO004: both are test-aot

[Target]
Cmd PublishAot() => new("dotnet", "publish"); // fixed
```

### ISO005: the class cannot be a build

The class is not `partial`, is nested in another type, generic, abstract or `file`-local, or does not derive directly from `IsotopeBuild`. The message says which. When the generator cannot add to the class, the compiler reports an error of its own beside it (CS0260 or CS0534), which goes away with ISO005.

```csharp title="C#"
class MyBuild(string[] args) : IsotopeBuild(args)            // ISO005: must be partial

partial class MyBuild(string[] args) : IsotopeBuild(args)    // fixed
```

## `DotNet`

```csharp
public static class DotNet
{
    public static Cmd Restore(string? project = null, IReadOnlyList<string>? extra = null);

    public static Cmd Build(string? project = null, string? configuration = null, bool noRestore = false,
        IReadOnlyList<string>? extra = null);

    public static Cmd Test(string? project = null, string? configuration = null, bool noBuild = false,
        IReadOnlyList<string>? extra = null);

    public static Cmd Pack(string? project = null, string? configuration = null, bool noBuild = false,
        string? output = null, IReadOnlyList<string>? extra = null);

    public static Cmd Publish(string? project = null, string? configuration = null, bool noRestore = false,
        string? output = null, IReadOnlyList<string>? extra = null);

    public static Cmd NuGetPush(string package, string? source = null, bool skipDuplicate = false,
        IReadOnlyList<string>? extra = null);
}
```

The six `dotnet` commands a build uses most. Each returns a [`Cmd`](https://atypical-consulting.github.io/Isotope/api.html#cmd): nothing starts until a target returns it, or [`Sh.Run`](https://atypical-consulting.github.io/Isotope/api.html#sh-run-cmd) runs it. It is in the `Isotope` namespace, so one `using Isotope;` is enough.

The package `Isotope.DotNet` ships with `Isotope`, at the same version, and brings it in: add `#:package Isotope.DotNet@0.6.1` above the examples. **That line needs version 0.3.0 or later**, the first one of this package. If [0.3.0 is not on NuGet yet](https://www.nuget.org/packages/Isotope.DotNet), the line does not work.

| Method | Runs | When `configuration` is left out |
| --- | --- | --- |
| `Restore` | `dotnet restore` | has none |
| `Build` | `dotnet build` | `Debug` |
| `Test` | `dotnet test` | `Debug` |
| `Pack` | `dotnet pack` | `Release` |
| `Publish` | `dotnet publish` | `Release` for a project on .NET 8 or later |
| `NuGetPush` | `dotnet nuget push` | has none |

- `project`: The project, solution or folder. Without it, `dotnet` looks in the current folder.
- `configuration`: `Debug`, `Release` or one of your own: `-c`. Pass the same one to every command: `dotnet` does not use the same default everywhere, as the table shows.
- `noRestore`: Skips the restore: `--no-restore`. Use it after a target that ran `Restore`.
- `noBuild`: Skips the restore and the build: `--no-build`. Use it after a target that ran `Build` with the same configuration.
- `output`: The folder for the result: `-o`.
- `package`: The `.nupkg` to send, or a pattern for several, such as `artifacts/*.nupkg`.
- `source`: The server to send to: `--source`. Its address, the full path of a folder (`dotnet` refuses a relative one), or a source name from `nuget.config`.
- `skipDuplicate`: Passes over a version the server already has, instead of failing: `--skip-duplicate`.
- `extra`: Every other argument, one string each, added last: `extra: ["-p:Version=1.2.3"]`.

There is no seventh command, and few parameters, on purpose: [No tool wrappers](https://atypical-consulting.github.io/Isotope/concepts.html#wrappers) says why. For any other `dotnet` command, write the `Cmd` yourself: `new Cmd("dotnet", "format")`.

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    string Configuration => Option("Release");   // --configuration

    [Target]
    Cmd Compile() => DotNet.Build(configuration: Configuration, extra: ["-p:ContinuousIntegrationBuild=true"]);

    [Target, After(nameof(Compile))]
    Cmd[] Pack() =>
    [
        DotNet.Pack("src/Core", Configuration, noBuild: true, output: "artifacts"),
        DotNet.Pack("src/Extras", Configuration, noBuild: true, output: "artifacts"),
    ];
}
```

### Which tests run

`dotnet test` has two test runners. VSTest is the default. Microsoft.Testing.Platform is used when `global.json` has `"test": { "runner": "Microsoft.Testing.Platform" }`. `DotNet.Test` writes a command that both accept, but what you add in `extra` depends on the runner:

| Runner | To run only some tests | When no test matches |
| --- | --- | --- |
| VSTest | `extra: ["--filter", "FullyQualifiedName~Login"]` | passes |
| Microsoft.Testing.Platform, with TUnit | `extra: ["--treenode-filter", "/*/*/LoginTests/*"]` | fails, with exit code 8 |

### Push to nuget.org

Put the API key in the `NUGET_API_KEY` environment variable before you start the build. `dotnet nuget push` reads it by itself.

```csharp title="Example"
return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Pack() => DotNet.Pack(output: "artifacts");

    // dotnet reads the key from NUGET_API_KEY.
    [Target, After(nameof(Pack))]
    Cmd Push() => DotNet.NuGetPush("artifacts/*.nupkg", source: "https://api.nuget.org/v3/index.json", skipDuplicate: true);
}
```

`NuGetPush` has no key parameter on purpose. Any program on the machine can read another program’s arguments, and they can end up in a log. Do not put the key in `extra` either. Without a key, `dotnet` prints a warning and sends the package anyway: a server that needs a key refuses it, and the target fails.

The pattern sends every package in the folder, even one left from an earlier build. Start from an empty folder, as a CI job does: nuget.org never lets you replace a version.

On GitHub Actions, you do not need to store a key. [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) gives each run a key that lasts about an hour. Allow your repository on nuget.org once, then:

```yaml title="GitHub Actions"
permissions:
  contents: read
  id-token: write   # lets the job prove to nuget.org which repository it is
steps:
  - uses: actions/checkout@v7
  - uses: actions/setup-dotnet@v6
    with:
      dotnet-version: 11.0.x
  - uses: NuGet/login@v1
    id: login
    with:
      user: your-nuget-user-name
  - run: dotnet run build.cs -- push
    env:
      NUGET_API_KEY: ${{ steps.login.outputs.NUGET_API_KEY }}
```

## `IsotopeMcp.Run`

```csharp
public static Task<int> Run(IsotopeBuild build);
public static Task<int> Run(string[] args, params Target[] targets);
```

Serves a build’s targets to an agent over the [Model Context Protocol](https://modelcontextprotocol.io/). Member of the static class `IsotopeMcp`, in the `Isotope.Mcp` namespace of the separate `Isotope.Mcp` package, so the core package stays dependency-free.

- **The first form** takes a [build class](https://atypical-consulting.github.io/Isotope/api.html#isotopebuild), with its own arguments and targets. `null` throws `ArgumentNullException`. **It needs version 0.3.0 or later.** The second form takes [`Target`](https://atypical-consulting.github.io/Isotope/api.html#target) values. Everything below is true of both.
- **Without the `--mcp` option** in the arguments, it is [`Build.Run`](https://atypical-consulting.github.io/Isotope/api.html#build-run): same arguments, same output, same exit code. The option is read as [`Params`](https://atypical-consulting.github.io/Isotope/api.html#params) reads options (any case, not after a bare `--`), without the environment fallback.
- **With `--mcp`**, it serves MCP over standard input and output until standard input closes, then returns `0`. Two targets with the same name print one `error:` line to standard error and return `2` before serving.
- **Standard output** carries the protocol in `--mcp` mode, so `Console.Out` is redirected to standard error until `Run` returns: a target or `Sh.Run` printing through it cannot corrupt the stream. Print nothing to standard output before calling `Run`: that output would still reach the client.
- **Tools**: the three tools below, each with an `outputSchema`: two read-only ones and `isotope_run`. A result carries `structuredContent` and the same JSON as a text block. Target names match ignoring case, as on the command line.

`Isotope.Mcp` ships with `Isotope`, at the same version, and brings it in: add `#:package Isotope.Mcp@0.6.1` above the examples, and `#:package Isotope.DotNet@0.6.1` above the first one. Setting it up in a client: [Use Isotope from an agent](https://atypical-consulting.github.io/Isotope/agents.html).

```csharp title="Example: a build class"
using Isotope;
using Isotope.Mcp;

return await IsotopeMcp.Run(new MyBuild(args));

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Restore() => DotNet.Restore();

    [Target, After(nameof(Restore))]
    Cmd Compile() => DotNet.Build(noRestore: true);
}
```

```csharp title="Example: Target values"
using Isotope;
using Isotope.Mcp;

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "--no-restore"], ct), restore);

return await IsotopeMcp.Run(args, restore, compile);
```

```bash title="Shell"
dotnet run build.cs -- compile    # runs the build as usual
dotnet run build.cs -- --mcp      # serves the targets to an MCP client on stdio
```

### `isotope_targets`

No input. Lists every target in plan order (dependencies first) with the targets it depends on and its level; targets of one level may run concurrently. Annotated `readOnlyHint: true`, `openWorldHint: false`.

```text title="JSON"
{"targets":[{"name":"restore","dependsOn":[],"level":0},{"name":"compile","dependsOn":["restore"],"level":1}]}
```

### `isotope_plan`

Input `{"targets": ["name", ...]}`, required and non-empty. Returns what running those targets would run, without running anything: the targets and their dependencies, grouped into levels. Read-only, like `isotope_targets`.

```text title="JSON"
{"levels":[["restore"],["compile"]]}
```

An unknown name is a tool error (`isError: true`), not a protocol error, and its text lists the names that exist: `unknown target 'nope'; known targets: restore, compile`. An empty or missing `targets` is a tool error too.

### `isotope_run`

Input `{"targets": ["name", ...]}`, as for `isotope_plan`. Runs those targets and their dependencies with [`Executor.Run`](https://atypical-consulting.github.io/Isotope/api.html#executor-run), as [`Build.Run`](https://atypical-consulting.github.io/Isotope/api.html#build-run) does, and returns one entry per planned target, in plan order. Annotated `readOnlyHint: false`, `destructiveHint: false`, `idempotentHint: false`, `openWorldHint: true`.

```text title="JSON"
{"succeeded":false,"targets":[
  {"name":"restore","outcome":"toolFailed","tool":"dotnet","exitCode":1,"outputTail":["error NU1101","Restore failed."]},
  {"name":"compile","outcome":"skipped","reason":"dependency 'restore' did not succeed"}]}
```

Each entry has the target’s `name`, an `outcome` naming the [`TargetOutcome`](https://atypical-consulting.github.io/Isotope/api.html#targetoutcome) case, and that case’s fields:

| `outcome` | Fields |
| --- | --- |
| `succeeded` | `durationMs` |
| `skipped` | `reason` |
| `cancelled` | none |
| `crashed` | `exception`: `{"type", "message"}`, no stack trace |
| `toolFailed` | `tool`, `exitCode`, `outputTail`: the tail’s lines as an array, trailing spaces trimmed as `Reporter.Write` prints them (at most 20, empty when the tail is blank) |
| `toolTimedOut` | `tool`, `afterMs` |
| `toolNotFound` | `tool` |
| `missingParameter` | `parameter`: the missing parameter’s name (`name` is the target’s) |
| `checkFailed` | `reason`: what failed |

- **`isError` is `true`** unless every target succeeded (`succeeded: false`), so the agent sees a failed build as a tool error it can act on.
- **Two text blocks**: the [`Reporter.Write`](https://atypical-consulting.github.io/Isotope/api.html#reporter-write) lines, for humans, then the JSON alone.
- **One run at a time.** A call while a run is in progress is a tool error (`a run is already in progress; wait for its result before starting another`) and runs nothing: two runs would race on the same outputs.
- **Unknown or missing names** give the same tool error as `isotope_plan`, and nothing runs.
- **Cancelling the request** (the client’s `notifications/cancelled`) cancels the run’s token: running targets end `Cancelled` and the rest do not start. As MCP asks of a cancelled request, no result is sent.
- **Tool output** streams to standard error, never to the protocol stream.
