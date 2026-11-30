# `Executor.Run`

`Executor.Run` runs an `ExecutionPlan` from `Planner.Plan` and returns one `TargetReport` per
target. It never throws for an expected failure: every way a target can end is a case of the
`TargetOutcome` union.

```csharp
public static Task<IReadOnlyList<TargetReport>> Run(ExecutionPlan plan, CancellationToken ct = default);

public sealed record TargetReport(Target Target, TargetOutcome Outcome);

public union TargetOutcome(Succeeded, Skipped, Cancelled, Crashed,
                           ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter);

public sealed record Succeeded(TimeSpan Duration);
public sealed record Skipped(string Reason);
public sealed record Crashed(Exception Error);
```

## Rules

- **Level by level.** Every target of a level starts at once, each on the thread pool; the next
  level starts when the whole level has finished.
- **Dependencies must succeed.** A target runs only if every dependency ended `Succeeded`.
  Otherwise it is `Skipped("dependency '<name>' did not succeed")`, naming its first such
  dependency. Independent targets keep running after a failure elsewhere.
- **Step results pass through.** `Ok` becomes `Succeeded` with the action's duration; `Cancelled`,
  `ToolFailed`, `ToolTimedOut`, `ToolNotFound` and `MissingParameter` are reported as they are.
- **Exceptions become `Crashed`.** An exception thrown by a target's action, synchronously or from
  its task, is reported as `Crashed` holding that exception. It never escapes `Executor.Run`.
- **Cancellation.** Once `ct` is cancelled, targets not yet started are reported `Cancelled`.
  Running targets receive `ct` and decide for themselves.
- **Plan order.** Reports come back in plan order, level by level.

## Example

```csharp
#:package Isotope@0.1.0
using Isotope;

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
    };
    Console.WriteLine($"{report.Target.Name}: {line}");
}
return 0;
```

Output:

```text
restore: ok in 1 ms
lint: ok in 1 ms
compile: dotnet exited with 1
test: skipped: dependency 'compile' did not succeed
```

The switch has no discard arm, so a new outcome case is a compile error until it is handled.
