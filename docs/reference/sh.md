# `Sh.Run`

Starts an external tool and returns a `Step`. It is the only way Isotope starts processes: there are
no tool wrappers, and there is no command string to quote.

```csharp
public static Task<Step> Run(
    string tool,
    IReadOnlyList<string> args,
    CancellationToken ct = default,
    TimeSpan? timeout = null,
    string? workingDirectory = null,
    TextWriter? output = null);          // default Console.Out
```

## Example

```csharp
Step step = await Sh.Run("dotnet", ["--version"], ct, timeout: TimeSpan.FromMinutes(1));

Console.WriteLine(step.Value switch
{
    Ok => "done",
    ToolFailed failed => $"{failed.Tool} exited with {failed.ExitCode}:\n{failed.OutputTail}",
    ToolTimedOut timedOut => $"{timedOut.Tool} ran longer than {timedOut.After}",
    ToolNotFound notFound => $"{notFound.Tool} is not installed",
    Cancelled => "cancelled",
    _ => "unexpected",
});
```

## Behaviour

| Situation | Result |
|---|---|
| Exit code 0 | `Ok` |
| Non-zero exit code | `ToolFailed(Tool, ExitCode, OutputTail)`: `OutputTail` holds the last 20 output lines, stdout and stderr interleaved as received, joined with `\n` |
| The executable cannot be found | `ToolNotFound(Tool)` |
| `timeout` elapses | the whole process tree is killed, then `ToolTimedOut(Tool, After)` |
| `ct` is cancelled (before or during the run) | the whole process tree is killed (nothing is started if `ct` was already cancelled), then `Cancelled` |
| `workingDirectory` does not exist | `DirectoryNotFoundException` (a bug in the build script, not an expected failure) |

- **Arguments are passed verbatim** through `ProcessStartInfo.ArgumentList`: spaces, quotes,
  backslashes and empty strings reach the tool unchanged on Linux, macOS and Windows.
- **Stdin is closed**, so a tool waiting for input sees end-of-file instead of hanging.
- **Output is streamed** line by line to `output` as it arrives. stdout and stderr are both read
  asynchronously, so a tool that writes a lot cannot deadlock. Lines are written under a lock on the
  writer, so concurrent runs that share a writer never interleave mid-line.

## Limits

- On Windows there is no `PATHEXT` lookup: call `npm.cmd`, not `npm`.
- Output is streamed, not returned. Only the 20-line tail of a failed run is kept.
