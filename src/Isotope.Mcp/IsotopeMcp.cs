using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Isotope.Mcp;

/// <summary>The entry point of a build program that can also serve its targets to an agent over MCP.</summary>
public static class IsotopeMcp
{
    /// <summary>
    /// With the <c>--mcp</c> option in <paramref name="args"/>, serves the targets over MCP on standard
    /// input and output until standard input closes, then returns <c>0</c>. Otherwise runs the build
    /// exactly as <see cref="Build.Run(string[], Target[])"/> does and returns its exit code.
    /// </summary>
    /// <remarks>
    /// <c>--mcp</c> is read as <see cref="Params"/> reads options (any case, <c>--mcp=...</c>; not after
    /// a bare <c>--</c>), without the environment fallback. In that mode standard output carries the
    /// protocol, so <see cref="Console.Out"/> is redirected to standard error until <c>Run</c> returns:
    /// a target or <see cref="Sh.Run"/> printing through it cannot corrupt the stream. Anything printed
    /// to standard output before calling <c>Run</c> still can. Two targets with the same name write an
    /// <c>error:</c> line to standard error and return <c>2</c> before serving.
    /// </remarks>
    public static async Task<int> Run(string[] args, params Target[] targets)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (new Params(args, _ => null).Get("mcp") is null)
            return await Build.Run(args, targets).ConfigureAwait(false);

        // The one process-wide write, and only in this mode: the transport writes the raw stdout
        // stream, everything that prints through Console.Out lands on stderr until Run returns.
        var stdout = Console.Out;
        Console.SetOut(Console.Error);
        try
        {
            return await Serve(Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.Error, CancellationToken.None, targets)
                .ConfigureAwait(false);
        }
        finally
        {
            Console.SetOut(stdout);
        }
    }

    internal static async Task<int> Serve(Stream input, Stream output, TextWriter error, CancellationToken ct, params Target[] targets)
    {
        var planned = Planner.Plan(targets);
        if (planned.Value is not ExecutionPlan all)
        {
            error.WriteLine($"error: two targets are named '{((DuplicateTargetName)planned.Value!).Name}'");
            return 2;
        }

        // Every target reachable from `targets`, in plan order: dependencies first.
        var known = all.Levels.SelectMany(level => level).ToList();
        var options = new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "isotope", Version = PackageVersion.Value },
            Handlers = new McpServerHandlers
            {
                ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = Tools() }),
                CallToolHandler = (request, _) => ValueTask.FromResult(request.Params?.Name switch
                {
                    "isotope_targets" => Targets(all),
                    "isotope_plan" => Plan(known, request.Params.Arguments),
                    // An unknown tool is a protocol error (JSON-RPC -32602) in MCP, not a tool result,
                    // and this exception is how the SDK's handler contract produces one.
                    var name => throw new McpProtocolException($"unknown tool '{name}'", McpErrorCode.InvalidParams),
                }),
            },
        };

        await using var server = McpServer.Create(new StreamServerTransport(input, output, "isotope"), options);
        await server.RunAsync(ct).ConfigureAwait(false);
        return 0;
    }

    // Hand-written schemas: no reflection-based inference, so the server stays AOT-clean.
    static List<Tool> Tools() =>
    [
        new()
        {
            Name = "isotope_targets",
            Description = "Lists every target of this build in plan order (dependencies first), with the targets it depends on and its level: targets of the same level may run concurrently. Call it first to learn the target names.",
            InputSchema = JsonElement.Parse("""{"type":"object","properties":{}}"""),
            OutputSchema = JsonElement.Parse("""
                {"type":"object","properties":{"targets":{"type":"array","items":{"type":"object","properties":{
                "name":{"type":"string"},"dependsOn":{"type":"array","items":{"type":"string"}},"level":{"type":"integer"}},
                "required":["name","dependsOn","level"]}}},"required":["targets"]}
                """),
            Annotations = new() { ReadOnlyHint = true, OpenWorldHint = false },
        },
        new()
        {
            Name = "isotope_plan",
            Description = "Shows what running the given targets would run, without running anything: the targets and their dependencies grouped into levels, in order; targets of one level may run concurrently. Names are case-insensitive.",
            InputSchema = JsonElement.Parse("""
                {"type":"object","properties":{"targets":{"type":"array","items":{"type":"string"},"minItems":1,
                "description":"Target names, as listed by isotope_targets."}},"required":["targets"]}
                """),
            OutputSchema = JsonElement.Parse("""
                {"type":"object","properties":{"levels":{"type":"array","items":{"type":"array","items":{"type":"string"}}}},"required":["levels"]}
                """),
            Annotations = new() { ReadOnlyHint = true, OpenWorldHint = false },
        },
    ];

    static CallToolResult Targets(ExecutionPlan all)
    {
        var targets = new JsonArray();
        for (var level = 0; level < all.Levels.Count; level++)
        {
            foreach (var target in all.Levels[level])
                targets.Add((JsonNode)new JsonObject { ["name"] = target.Name, ["dependsOn"] = Names(target.DependsOn), ["level"] = level });
        }

        return Success(new JsonObject { ["targets"] = targets });
    }

    static CallToolResult Plan(List<Target> known, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || !arguments.TryGetValue("targets", out var names) || names.ValueKind != JsonValueKind.Array
            || names.GetArrayLength() == 0 || names.EnumerateArray().Any(name => name.ValueKind != JsonValueKind.String))
            return Failure("'targets' must be a non-empty array of target names");

        var requested = new List<Target>();
        foreach (var name in names.EnumerateArray().Select(name => name.GetString()))
        {
            if (known.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } target)
                return Failure($"unknown target '{name}'; known targets: {string.Join(", ", known.Select(t => t.Name))}");
            requested.Add(target);
        }

        // A subset of a graph that planned cleanly plans cleanly too: anything else is a bug.
        var plan = (ExecutionPlan)Planner.Plan(requested).Value!;
        return Success(new JsonObject { ["levels"] = new JsonArray([.. plan.Levels.Select(level => (JsonNode)Names(level))]) });
    }

    static JsonArray Names(IEnumerable<Target> targets) => new([.. targets.Select(target => (JsonNode)target.Name)]);

    // structuredContent plus the same JSON as text, for clients that only read text.
    static CallToolResult Success(JsonObject result)
    {
        var json = result.ToJsonString();
        return new CallToolResult { StructuredContent = JsonElement.Parse(json), Content = [new TextContentBlock { Text = json }] };
    }

    static CallToolResult Failure(string message) =>
        new() { IsError = true, Content = [new TextContentBlock { Text = message }] };

    // One entry per TargetOutcome case: the switch has no default arm, so a new case fails to compile
    // here (CS8509) instead of vanishing from the result. `name` is the target's, so the missing
    // parameter's name goes under `parameter`.
    internal static JsonObject Entry(TargetReport report)
    {
        var name = report.Target.Name;
        return report.Outcome switch
        {
            Succeeded s => new JsonObject { ["name"] = name, ["outcome"] = "succeeded", ["durationMs"] = (long)s.Duration.TotalMilliseconds },
            Skipped s => new JsonObject { ["name"] = name, ["outcome"] = "skipped", ["reason"] = s.Reason },
            Cancelled => new JsonObject { ["name"] = name, ["outcome"] = "cancelled" },
            Crashed c => new JsonObject { ["name"] = name, ["outcome"] = "crashed", ["exception"] = Exception(c.Error.GetType().Name, c.Error.Message) },
            ToolFailed f => new JsonObject { ["name"] = name, ["outcome"] = "toolFailed", ["tool"] = f.Tool, ["exitCode"] = f.ExitCode, ["outputTail"] = Lines(f.OutputTail) },
            ToolTimedOut t => new JsonObject { ["name"] = name, ["outcome"] = "toolTimedOut", ["tool"] = t.Tool, ["afterMs"] = (long)t.After.TotalMilliseconds },
            ToolNotFound n => new JsonObject { ["name"] = name, ["outcome"] = "toolNotFound", ["tool"] = n.Tool },
            MissingParameter m => new JsonObject { ["name"] = name, ["outcome"] = "missingParameter", ["parameter"] = m.Name },
            // default(TargetOutcome): a caller bug, never a pass (as Reporter reads it).
            null => new JsonObject { ["name"] = name, ["outcome"] = "crashed", ["exception"] = Exception("", "no outcome") },
        };

        static JsonObject Exception(string type, string message) => new() { ["type"] = type, ["message"] = message };

        // The lines of a tail, as Reporter splits them; a blank tail has none.
        static JsonArray Lines(string tail) => string.IsNullOrWhiteSpace(tail)
            ? []
            : new([.. tail.ReplaceLineEndings("\n").Split('\n').Select(line => (JsonNode)line)]);
    }
}
