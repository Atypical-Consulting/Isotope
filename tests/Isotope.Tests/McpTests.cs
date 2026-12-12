using System.Diagnostics;
using System.IO.Pipelines;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Isotope.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Isotope.Tests;

public class McpTests
{
    private static readonly string Child = Path.Combine(
        AppContext.BaseDirectory, "testchild", OperatingSystem.IsWindows() ? "Isotope.TestChild.exe" : "Isotope.TestChild");

    private static Target T(string name, Step result, params Target[] dependsOn) => new(name, _ => Task.FromResult(result), dependsOn);

    // The shape of the repository's own build.cs.
    private static Target[] RepoBuild()
    {
        var restore = T("restore", new Ok());
        var compile = T("compile", new Ok(), restore);
        return [restore, compile, T("test", new Ok(), compile), T("test-aot", new Ok(), compile), T("pack", new Ok(), compile)];
    }

    // Serves `targets` over an in-memory stream pair, drives it with the SDK client, and checks the
    // server stops with 0 once its input closes.
    private static async Task<T> WithClient<T>(Func<McpClient, Task<T>> use, params Target[] targets)
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        using var error = new StringWriter();
        var server = IsotopeMcp.Serve(toServer.Reader.AsStream(), toClient.Writer.AsStream(), error, CancellationToken.None, targets);

        T result;
        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())))
        {
            result = await use(client);
        }

        // The client leaves the streams it was given open: close "stdin" the way a host does.
        await toServer.Writer.CompleteAsync();

        await Assert.That(await server.WaitAsync(TimeSpan.FromSeconds(10))).IsEqualTo(0);
        await Assert.That(error.ToString()).IsEqualTo("");
        return result;
    }

    private static async Task<CallToolResult> Call(McpClient client, string tool, string? arguments = null, CancellationToken ct = default) =>
        await client.CallToolAsync(new CallToolRequestParams
        {
            Name = tool,
            Arguments = arguments is null ? null : new Dictionary<string, JsonElement> { ["targets"] = JsonElement.Parse(arguments) },
        }, ct);

    private static string Text(CallToolResult result) => string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    private static string Structured(CallToolResult result) => result.StructuredContent?.GetRawText() ?? "<none>";

    [Test]
    public async Task Run_without_mcp_returns_what_Build_Run_returns()
    {
        var ok = T("ok", new Ok());
        var failing = T("failing", new ToolFailed("dotnet", 1, ""), ok);
        // After a bare `--`, `--mcp` is a target name, as Params reads it: not the option.
        string[][] cases = [["ok"], ["failing"], ["nope"], ["--configuration", "Debug"], ["--", "--mcp"]];

        var codes = new List<string>();
        foreach (var args in cases)
        {
            codes.Add($"{await IsotopeMcp.Run(args, ok, failing)}={await Build.Run(args, ok, failing)}");
        }

        await Assert.That(string.Join(" ", codes)).IsEqualTo("0=0 1=1 2=2 2=2 2=2");
    }

    [Test]
    public async Task ListTools_lists_the_three_tools_with_output_schemas_and_only_run_writing()
    {
        var tools = await WithClient(async client => (await client.ListToolsAsync(new ListToolsRequestParams())).Tools, RepoBuild());

        await Assert.That(string.Join(", ", tools.Select(tool => tool.Name))).IsEqualTo("isotope_targets, isotope_plan, isotope_run");
        await Assert.That(tools.Take(2).All(tool => tool.Annotations is { ReadOnlyHint: true, OpenWorldHint: false })).IsTrue();
        await Assert.That(tools[2].Annotations is { ReadOnlyHint: false, DestructiveHint: false, IdempotentHint: false, OpenWorldHint: true }).IsTrue();

        // The keys agents send and read: the schemas' `required` lists.
        static string Required(JsonElement? schema, string? arrayProperty = null)
        {
            var node = schema!.Value;
            if (arrayProperty is not null)
            {
                node = node.GetProperty("properties").GetProperty(arrayProperty).GetProperty("items");
            }

            return node.GetProperty("required").GetRawText();
        }

        var targets = tools[0];
        var plan = tools[1];
        var run = tools[2];
        await Assert.That(targets.InputSchema.GetProperty("properties").GetRawText()).IsEqualTo("{}");
        await Assert.That(Required(plan.InputSchema)).IsEqualTo("""["targets"]""");
        await Assert.That(Required(run.InputSchema)).IsEqualTo("""["targets"]""");
        await Assert.That(Required(targets.OutputSchema)).IsEqualTo("""["targets"]""");
        await Assert.That(Required(targets.OutputSchema, "targets")).IsEqualTo("""["name","dependsOn","level"]""");
        await Assert.That(Required(plan.OutputSchema)).IsEqualTo("""["levels"]""");
        await Assert.That(Required(run.OutputSchema)).IsEqualTo("""["succeeded","targets"]""");
        await Assert.That(Required(run.OutputSchema, "targets")).IsEqualTo("""["name","outcome"]""");
        // Every outcome Entry writes (McpOutcomeTests), so a client validating against the schema accepts it.
        await Assert.That(run.OutputSchema!.Value.GetProperty("properties").GetProperty("targets").GetProperty("items").GetProperty("properties").GetProperty("outcome").GetProperty("enum").GetRawText())
            .IsEqualTo("""["succeeded","skipped","cancelled","crashed","toolFailed","toolTimedOut","toolNotFound","missingParameter","checkFailed"]""");
    }

    [Test]
    public async Task Targets_on_the_repo_build_lists_targets_in_plan_order_with_dependencies_and_levels()
    {
        var result = await WithClient(client => Call(client, "isotope_targets"), RepoBuild());

        const string expected = """{"targets":[{"name":"restore","dependsOn":[],"level":0},{"name":"compile","dependsOn":["restore"],"level":1},{"name":"test","dependsOn":["compile"],"level":2},{"name":"test-aot","dependsOn":["compile"],"level":2},{"name":"pack","dependsOn":["compile"],"level":2}]}""";
        await Assert.That(result.IsError ?? false).IsFalse();
        await Assert.That(Structured(result)).IsEqualTo(expected);
        await Assert.That(Text(result)).IsEqualTo(expected);
    }

    [Test]
    public async Task Plan_matches_names_case_insensitively_and_returns_dependencies_by_level()
    {
        var result = await WithClient(client => Call(client, "isotope_plan", """["TEST"]"""), RepoBuild());

        await Assert.That(result.IsError ?? false).IsFalse();
        await Assert.That(Structured(result)).IsEqualTo("""{"levels":[["restore"],["compile"],["test"]]}""");
        await Assert.That(Text(result)).IsEqualTo("""{"levels":[["restore"],["compile"],["test"]]}""");
    }

    [Test]
    public async Task Plan_unknown_target_is_a_tool_error_listing_the_known_targets()
    {
        var result = await WithClient(client => Call(client, "isotope_plan", """["nope"]"""), RepoBuild());

        await Assert.That(result.IsError ?? false).IsTrue();
        await Assert.That(Text(result)).IsEqualTo("unknown target 'nope'; known targets: restore, compile, test, test-aot, pack");
    }

    [Test]
    public async Task Plan_without_target_names_is_a_tool_error()
    {
        // No arguments, a string, a number in the array, an empty array.
        string?[] malformed = [null, "\"test\"", "[1]", "[]"];
        var answers = await WithClient(async client =>
        {
            var results = new List<string>();
            foreach (var arguments in malformed)
            {
                var result = await Call(client, "isotope_plan", arguments);
                results.Add($"{result.IsError}: {Text(result)}");
            }

            return results;
        }, RepoBuild());

        await Assert.That(string.Join("\n", answers)).IsEqualTo(string.Join("\n", Enumerable.Repeat(
            "True: 'targets' must be a non-empty array of target names", malformed.Length)));
    }

    [Test]
    public async Task Serve_duplicate_target_name_returns_2_before_serving()
    {
        using var error = new StringWriter { NewLine = "\n" };
        var code = await IsotopeMcp.Serve(Stream.Null, Stream.Null, error, CancellationToken.None, T("a", new Ok()), T("A", new Ok()));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error.ToString()).IsEqualTo("error: two targets are named 'A'\n");
    }

    // The child serves through the public entry point over real stdio while a background loop keeps
    // writing to Console.Out: every response must still parse (a corrupted one never arrives).
    [Test]
    public async Task Run_with_mcp_keeps_Console_Out_off_the_protocol_stream()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var client = await McpClient.CreateAsync(new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = Child,
            Arguments = ["mcp"],
        }), cancellationToken: timeout.Token);

        // The child's noise starts once Console.Out is redirected, or after 1 s without a redirect:
        // every request below crosses the stream while it runs, either way.
        await Task.Delay(TimeSpan.FromMilliseconds(1500), timeout.Token);

        var answers = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            var tools = await client.ListToolsAsync(new ListToolsRequestParams(), timeout.Token);
            var plan = await Call(client, "isotope_plan", """["b"]""", timeout.Token);
            answers.Add($"{tools.Tools.Count} {Structured(plan)}");
        }

        await Assert.That(answers.Distinct().Single()).IsEqualTo("""3 {"levels":[["a"],["b"]]}""");
    }

    private static ProcessStartInfo ChildStart(params string[] args)
    {
        var start = new ProcessStartInfo(Child, args) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("ISOTOPE_API_KEY"); // it would be the option a test leaves out
        return start;
    }

    // One MCP session with the build class of Isotope.TestChild: the tool results, in order. Reads raw
    // standard output, because a client may skip a line that is not a message: every line must be one.
    private static async Task<List<JsonElement>> ClassSession(string[] arguments, params (string Tool, string Arguments)[] calls)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var start = ChildStart(["mcp-class", .. arguments]);
        start.Environment["GITHUB_ACTIONS"] = "true"; // an annotation there would not be a message
        using var child = Process.Start(start)!;
        child.BeginErrorReadLine();

        async Task Send(string message)
        {
            await child.StandardInput.WriteLineAsync(message.AsMemory(), timeout.Token);
            await child.StandardInput.FlushAsync(timeout.Token);
        }

        async Task<JsonElement> Ask(int id, string method, string parameters)
        {
            await Send($$"""{"jsonrpc":"2.0","id":{{id}},"method":"{{method}}","params":{{parameters}}}""");
            while (true)
            {
                var line = await child.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new InvalidOperationException("standard output closed early");
                var message = JsonElement.Parse(line);
                if (message.TryGetProperty("id", out var answered) && answered.GetInt32() == id)
                {
                    return message.GetProperty("result");
                }
            }
        }

        await Ask(1, "initialize", """{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"0"}}""");
        await Send("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");

        var results = new List<JsonElement>();
        foreach (var (tool, toolArguments) in calls)
        {
            results.Add(await Ask(results.Count + 2, "tools/call", $$"""{"name":"{{tool}}","arguments":{{toolArguments}}}"""));
        }

        child.StandardInput.Close();
        await Assert.That(await child.StandardOutput.ReadToEndAsync(timeout.Token)).IsEqualTo("");
        await child.WaitForExitAsync(timeout.Token);
        await Assert.That(child.ExitCode).IsEqualTo(0);
        return results;
    }

    // Each target's name and outcome, then the reason or the missing parameter's name.
    private static string Outcomes(JsonElement result) => string.Join("; ", result.GetProperty("structuredContent").GetProperty("targets").EnumerateArray()
        .Select(target => string.Join(' ', target.EnumerateObject().Where(field => field.Name != "durationMs").Select(field => field.Value.GetString()))));

    private static bool IsError(JsonElement result) => result.TryGetProperty("isError", out var error) && error.GetBoolean();

    [Test]
    public async Task Build_class_lists_its_targets_and_plans()
    {
        var results = await ClassSession(["--mcp"], ("isotope_targets", "{}"), ("isotope_plan", """{"targets":["push"]}"""));

        await Assert.That(results[0].GetProperty("structuredContent").GetRawText()).IsEqualTo(
            """{"targets":[{"name":"say","dependsOn":[],"level":0},{"name":"print","dependsOn":["say"],"level":1},{"name":"check-coverage","dependsOn":["print"],"level":2},{"name":"push","dependsOn":["print"],"level":2}]}""");
        await Assert.That(results[1].GetProperty("structuredContent").GetRawText()).IsEqualTo("""{"levels":[["say"],["print"],["push"]]}""");
    }

    [Test]
    public async Task Build_class_run_reports_success_checkFailed_and_missingParameter()
    {
        var results = await ClassSession(["--mcp"],
            ("isotope_run", """{"targets":["print"]}"""),
            ("isotope_run", """{"targets":["check-coverage"]}"""),
            ("isotope_run", """{"targets":["push"]}"""));

        await Assert.That(results.Select(IsError).SequenceEqual([false, true, true])).IsTrue();
        await Assert.That(Outcomes(results[0])).IsEqualTo("say succeeded; print succeeded");
        await Assert.That(Outcomes(results[1])).IsEqualTo("say succeeded; print succeeded; check-coverage checkFailed no coverage report");
        await Assert.That(Outcomes(results[2])).IsEqualTo("say succeeded; print succeeded; push missingParameter api-key");
    }

    [Test]
    public async Task Build_class_options_next_to_mcp_reach_its_targets()
    {
        var results = await ClassSession(["--api-key", "secret", "--mcp"], ("isotope_run", """{"targets":["push"]}"""));

        await Assert.That(Outcomes(results[0])).IsEqualTo("say succeeded; print succeeded; push succeeded");
    }

    [Test]
    public async Task Build_class_without_mcp_prints_and_returns_what_its_own_Run_does()
    {
        static async Task<(string Text, int Code)> Output(string[] args)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            using var child = Process.Start(ChildStart(args))!;
            child.StandardInput.Close();
            var error = child.StandardError.ReadToEndAsync(timeout.Token);
            var output = await child.StandardOutput.ReadToEndAsync(timeout.Token);
            await child.WaitForExitAsync(timeout.Token);
            // Durations differ between two runs.
            return (Regex.Replace($"{output}--- {await error}", @"\(\d+\.\d s\)", "(time)"), child.ExitCode);
        }

        string[][] cases = [[], ["print"], ["check-coverage", "--api-key", "x"], ["nope"], ["--", "--mcp"]];
        var codes = new List<int>();
        foreach (var args in cases)
        {
            var direct = await Output(["class", .. args]);
            await Assert.That(await Output(["mcp-class", .. args])).IsEqualTo(direct);
            codes.Add(direct.Code);
        }

        await Assert.That(string.Join(' ', codes)).IsEqualTo("0 0 1 2 2");
    }

    [Test]
    public async Task Run_null_build_class_throws()
    {
        await Assert.That(async () => await IsotopeMcp.Run((IsotopeBuild)null!)).Throws<ArgumentNullException>();
    }

    // Raw stdout, not McpClient: a client may skip a line that is not a message.
    [Test]
    public async Task Run_with_mcp_on_GitHub_Actions_writes_no_annotation_on_stdout()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var start = new ProcessStartInfo(Child, ["mcp"]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["GITHUB_ACTIONS"] = "true";
        using var child = Process.Start(start)!;
        try
        {
            child.BeginErrorReadLine();
            string[] requests =
            [
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"0"}}}""",
                """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
                """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"isotope_run","arguments":{"targets":["fails"]}}}""",
            ];
            foreach (var request in requests)
            {
                await child.StandardInput.WriteLineAsync(request);
            }

            await child.StandardInput.FlushAsync(timeout.Token);

            var lines = new List<string>();
            do
            {
                lines.Add(await child.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new InvalidOperationException("stdout closed early"));
            }
            while (!lines[^1].Contains("\"id\":2", StringComparison.Ordinal));
            child.StandardInput.Close(); // ends the server; the child's noise may follow on stdout
            var rest = await child.StandardOutput.ReadToEndAsync(timeout.Token);

            await Assert.That(lines.All(line => line.StartsWith('{'))).IsTrue();
            await Assert.That(lines[^1]).Contains("FAIL   fails: no");
            await Assert.That(string.Join("\n", lines) + rest).DoesNotContain("::error");
        }
        finally
        {
            child.Kill(); // does nothing once it exited
        }
    }

    [Test]
    public async Task Call_unknown_tool_is_a_protocol_error_naming_it()
    {
        var message = await WithClient(async client =>
        {
            try
            {
                await Call(client, "nope");
                return "no error";
            }
            catch (McpProtocolException e)
            {
                return $"{e.ErrorCode}: {e.Message}";
            }
        }, RepoBuild());

        await Assert.That(message).IsEqualTo("InvalidParams: Request failed (remote): unknown tool 'nope'");
    }

    [Test]
    public async Task Run_target_returning_Ok_gives_a_succeeded_entry_with_its_duration()
    {
        var result = await WithClient(client => Call(client, "isotope_run", """["ok"]"""), T("ok", new Ok()));

        var structured = result.StructuredContent!.Value;
        var entry = structured.GetProperty("targets").EnumerateArray().Single();
        await Assert.That(result.IsError ?? false).IsFalse();
        await Assert.That($"{structured.GetProperty("succeeded")} {entry.GetProperty("name")} {entry.GetProperty("outcome")} {entry.GetProperty("durationMs").ValueKind}")
            .IsEqualTo("True ok succeeded Number");
        await Assert.That(Text(result)).StartsWith("OK     ok (");
        await Assert.That(Text(result)).EndsWith("s)\n" + Structured(result));
    }

    [Test]
    public async Task Run_failing_dependency_is_an_error_with_its_output_tail_and_skips_its_dependent()
    {
        var restore = T("restore", new ToolFailed("dotnet", 1, "error NU1101\nRestore failed."));
        var result = await WithClient(client => Call(client, "isotope_run", """["compile"]"""), restore, T("compile", new Ok(), restore));

        const string json = """{"succeeded":false,"targets":[{"name":"restore","outcome":"toolFailed","tool":"dotnet","exitCode":1,"outputTail":["error NU1101","Restore failed."]},{"name":"compile","outcome":"skipped","reason":"dependency 'restore' did not succeed"}]}""";
        await Assert.That(result.IsError ?? false).IsTrue();
        // The SDK re-escapes structuredContent on the wire (' as \u0027): the same JSON value.
        await Assert.That(JsonElement.DeepEquals(result.StructuredContent!.Value, JsonElement.Parse(json))).IsTrue();
        // Two text blocks: the reporter's lines, then the JSON alone, for a client that parses the text.
        await Assert.That(result.Content.OfType<TextContentBlock>().Last().Text).IsEqualTo(json);
        await Assert.That(Text(result)).IsEqualTo(
            "FAIL   restore: dotnet exited with code 1\n    error NU1101\n    Restore failed.\nSKIP   compile: dependency 'restore' did not succeed\n" + json);
    }

    [Test]
    public async Task Run_unknown_target_runs_nothing_and_lists_the_known_targets()
    {
        var ran = 0;
        var counted = new Target("counted", _ =>
        {
            Interlocked.Increment(ref ran);
            return Task.FromResult<Step>(new Ok());
        });
        var result = await WithClient(client => Call(client, "isotope_run", """["counted", "nope"]"""), counted);

        await Assert.That(result.IsError ?? false).IsTrue();
        await Assert.That(Text(result)).IsEqualTo("unknown target 'nope'; known targets: counted");
        await Assert.That(ran).IsEqualTo(0);
    }

    // The client cancelling its call sends notifications/cancelled: the server cancels the run's token
    // and, as MCP asks of a cancelled request, sends no answer; it keeps serving the next one.
    [Test]
    public async Task Run_request_cancelled_by_the_client_cancels_the_waiting_target(CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new Target("waiting", async ct =>
        {
            started.SetResult();
            try
            {
                // Never completes: only the run's token ends it.
                await new TaskCompletionSource().Task.WaitAsync(ct);
                return new Ok();
            }
            finally
            {
                stopped.SetResult();
            }
        });

        var answers = await WithClient(async client =>
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var call = Call(client, "isotope_run", """["waiting"]""", cancel.Token);
            await started.Task.WaitAsync(cancellationToken);
            await cancel.CancelAsync();

            string outcome;
            try
            {
                outcome = $"answered: {Structured(await call)}";
            }
            catch (OperationCanceledException)
            {
                outcome = "call cancelled";
            }

            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            var plan = await Call(client, "isotope_plan", """["waiting"]""", cancellationToken);
            return $"{outcome}, target stopped, then {Structured(plan)}";
        }, waiting);

        await Assert.That(answers).IsEqualTo("""call cancelled, target stopped, then {"levels":[["waiting"]]}""");
    }

    [Test]
    public async Task RunTargets_cancelled_while_a_target_waits_on_its_token_gives_a_cancelled_entry(CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new Target("waiting", async ct =>
        {
            started.SetResult();
            await new TaskCompletionSource().Task.WaitAsync(ct);
            return new Ok();
        });

        // The handler's own token, which the request's cancellation cancels (the test above).
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var oneRun = new SemaphoreSlim(1, 1);
        var running = IsotopeMcp.RunTargets([waiting], new Dictionary<string, JsonElement> { ["targets"] = JsonElement.Parse("""["waiting"]""") }, oneRun, cancel.Token);
        await started.Task.WaitAsync(cancellationToken);
        await cancel.CancelAsync();
        var result = await running;

        const string json = """{"succeeded":false,"targets":[{"name":"waiting","outcome":"cancelled"}]}""";
        await Assert.That(result.IsError ?? false).IsTrue();
        await Assert.That(Structured(result)).IsEqualTo(json);
        await Assert.That(Text(result)).IsEqualTo("CANCEL waiting\n" + json);
    }

    [Test]
    public async Task Run_while_another_run_is_in_progress_is_a_tool_error_and_runs_nothing(CancellationToken cancellationToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        var gated = new Target("gated", async ct =>
        {
            Interlocked.Increment(ref runs);
            started.TrySetResult();
            await release.Task.WaitAsync(ct);
            return new Ok();
        });

        var answers = await WithClient(async client =>
        {
            var first = Call(client, "isotope_run", """["gated"]""", cancellationToken);
            await started.Task.WaitAsync(cancellationToken);
            var second = await Call(client, "isotope_run", """["gated"]""", cancellationToken);
            release.SetResult();
            var done = await first;
            return $"{second.IsError}: {Text(second)} | {done.IsError}";
        }, gated);

        await Assert.That(answers).IsEqualTo("True: a run is already in progress; wait for its result before starting another | False");
        await Assert.That(runs).IsEqualTo(1);
    }
}
