<!-- Generated from agents.html by scripts/gen-llms.cs. Do not edit: edit the page, then run the script. -->

# Use Isotope from an agent

An agent that runs `dotnet run build.cs -- test` gets a log back and has to guess from the text what failed. With `Isotope.Mcp`, the same build answers over the [Model Context Protocol](https://modelcontextprotocol.io/): each target comes back as a typed outcome, with the tool that failed, its exit code, the tail of its output, and the targets skipped because of it.

## Change build.cs

Add the [`Isotope.Mcp` package](https://www.nuget.org/packages/Isotope.Mcp) and `using Isotope.Mcp;`, then return [`IsotopeMcp.Run(new MyBuild(args))`](https://atypical-consulting.github.io/Isotope/api.html#isotopemcp-run) instead of `new MyBuild(args).Run()`. The class does not change:

```csharp title="build.cs"
#:package Isotope.Mcp@0.3.1
#:package Isotope.DotNet@0.3.1
using Isotope;
using Isotope.Mcp;

return await IsotopeMcp.Run(new MyBuild(args));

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

Both packages bring `Isotope` in. Give them the same version. **This file needs version 0.3.0 or later.** If [0.3.0 is not on NuGet yet](https://www.nuget.org/packages/Isotope.Mcp), use the form below, which works with 0.2.0.

```bash title="Shell"
dotnet run build.cs -- test     # runs the build as usual
dotnet run build.cs -- --mcp    # serves the targets to an MCP client on stdio
```

Without `--mcp` nothing changes: same output, same exit codes, so CI keeps running the file as before. Isotope’s own [`build.cs`](https://github.com/Atypical-Consulting/Isotope/blob/main/build.cs) is a class served this way.

### Without a class

A build made of `Target` values returns `IsotopeMcp.Run` instead of `Build.Run`, with the same arguments:

```csharp title="build.cs"
#:package Isotope.Mcp@0.3.1
using Isotope;
using Isotope.Mcp;

var config = new Params(args).Get("configuration", "Release");

Target restore = new("restore", ct => Sh.Run("dotnet", ["restore"], ct));
Target compile = new("compile", ct => Sh.Run("dotnet", ["build", "-c", config, "--no-restore"], ct), restore);
Target test    = new("test",    ct => Sh.Run("dotnet", ["test", "--no-build", "-c", config], ct), compile);

return await IsotopeMcp.Run(args, restore, compile, test);
```

## Connect Claude Code

Add `.mcp.json` at the root of the repository, next to `build.cs`, and commit it: everyone who opens the repository in Claude Code gets the server.

```text title=".mcp.json"
{
  "mcpServers": {
    "isotope": {
      "command": "dotnet",
      "args": ["run", "build.cs", "--", "--mcp"]
    }
  }
}
```

Start Claude Code from the repository root and approve the project server when it asks. `claude mcp list` then shows `isotope`, and the agent sees the three tools below.

Each start runs `dotnet run build.cs`, which first compiles `build.cs` when it, or a project it references, has changed. A cold compile can outlast the client’s startup timeout (Claude Code drops a server that has not connected after 30 seconds), and a `build.cs` that does not compile cannot serve at all. Run `dotnet build build.cs` before starting the client, or raise Claude Code’s startup timeout with the `MCP_TIMEOUT` environment variable, in milliseconds:

```bash title="Shell"
dotnet build build.cs           # compile once, so the server starts at once
MCP_TIMEOUT=120000 claude       # or allow 2 minutes for the server to start
```

### Long builds and the tool timeout

`isotope_run` answers once, when the whole run has ended, and sends no progress notifications in between. A client that stops waiting gets no result; if it sends `notifications/cancelled`, the build is cancelled too: running targets end `Cancelled` and the rest do not start. So give the client a tool-call timeout above your longest build.

Claude Code aborts a call to a stdio server after 30 minutes with no response and no progress notification. For a longer build, add a `timeout` in milliseconds to the server’s entry: it caps that server’s tool calls, in place of the `MCP_TOOL_TIMEOUT` environment variable, and raises its idle window to the same value.

```text title=".mcp.json"
{
  "mcpServers": {
    "isotope": {
      "command": "dotnet",
      "args": ["run", "build.cs", "--", "--mcp"],
      "timeout": 3600000
    }
  }
}
```

For every server at once, set `MCP_TOOL_TIMEOUT` and `CLAUDE_CODE_MCP_TOOL_IDLE_TIMEOUT` (both in milliseconds) in the environment that starts Claude Code. Details: [MCP in Claude Code](https://code.claude.com/docs/en/mcp).

## Other clients

Any MCP client that starts a stdio server takes the same three things: the command `dotnet`, the arguments `run build.cs -- --mcp`, and the repository root as working directory, since the targets run their tools there. In VS Code, for example, that is `.vscode/mcp.json`:

```text title=".vscode/mcp.json"
{
  "servers": {
    "isotope": {
      "type": "stdio",
      "command": "dotnet",
      "args": ["run", "build.cs", "--", "--mcp"],
      "cwd": "${workspaceFolder}"
    }
  }
}
```

## The three tools

| Tool | Input | Returns |
| --- | --- | --- |
| [`isotope_targets`](https://atypical-consulting.github.io/Isotope/api.html#isotope-targets) | none | Every target in plan order, with its dependencies and level. Read-only. |
| [`isotope_plan`](https://atypical-consulting.github.io/Isotope/api.html#isotope-plan) | `{"targets": [...]}` | The levels that running those targets would run. Runs nothing. |
| [`isotope_run`](https://atypical-consulting.github.io/Isotope/api.html#isotope-run) | `{"targets": [...]}` | Runs them with their dependencies; one typed outcome per target. |

A typical loop: the agent lists the targets, runs `test`, reads which target failed and why, changes the code, and runs `test` again. A failed run is a tool error (`isError: true`) whose result names each target’s outcome:

```text title="JSON"
{"succeeded":false,"targets":[
  {"name":"restore","outcome":"toolFailed","tool":"dotnet","exitCode":1,"outputTail":["error NU1101","Restore failed."]},
  {"name":"compile","outcome":"skipped","reason":"dependency 'restore' did not succeed"}]}
```

The agent learns that `dotnet` exited with 1 during `restore`, with the last lines it printed, and that `compile` never started, without parsing a log. One run at a time: a second `isotope_run` while one is in progress is a tool error and runs nothing. Every outcome and its fields: [`isotope_run`](https://atypical-consulting.github.io/Isotope/api.html#isotope-run) in the API reference.

## Keep standard output for the protocol

With `--mcp`, standard output carries the protocol. `IsotopeMcp.Run` sends `Console.Out` to standard error while it serves, and the tools’ output streams there too, so targets print as usual. It cannot catch what comes before the call: print nothing to standard output in `build.cs` before `IsotopeMcp.Run`, or the client receives it as a broken message.
