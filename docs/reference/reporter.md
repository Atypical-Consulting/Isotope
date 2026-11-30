# `Reporter.Write`

Writes one line per `TargetReport` and returns the process exit code. `Build.Run` calls it after a
run; call it yourself when you drive `Planner` and `Executor` directly.

```csharp
public static int Write(IReadOnlyList<TargetReport> reports, TextWriter output); // returns the exit code
```

Returns `0` when every outcome is `Succeeded` (or there are no reports), otherwise `1`.

## Lines

Labels are ASCII, so no console encoding can garble them. One line shape per `TargetOutcome` case:

| Outcome | Line |
|---|---|
| `Succeeded` | `OK     compile (4.9 s)` |
| `Skipped` | `SKIP   test: dependency 'compile' did not succeed` |
| `Cancelled` | `CANCEL test` |
| `Crashed` | `CRASH  test: InvalidOperationException: boom` |
| `ToolFailed` | `FAIL   compile: dotnet exited with code 1` |
| `ToolTimedOut` | `FAIL   test: dotnet timed out after 90 s` |
| `ToolNotFound` | `FAIL   pack: nuget not found` |
| `MissingParameter` | `FAIL   push: missing parameter 'api-key'` |

`ToolFailed` does not repeat the tool's output: `Sh.Run` has already streamed it. A multi-line
exception message is joined onto one line.

## Example

```csharp
#:package Isotope@0.1.0
using Isotope;

Target compile = new("compile", ct => Sh.Run("dotnet", ["build"], ct));

if (Planner.Plan([compile]).Value is not ExecutionPlan plan)
    return 2;

return Reporter.Write(await Executor.Run(plan), Console.Out);
```
