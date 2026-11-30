namespace Isotope;

/// <summary>The entry point of a build program.</summary>
public static class Build
{
    /// <summary>
    /// Runs the targets named in <paramref name="args"/> and their dependencies, prints one line per
    /// target to the console and returns the process exit code. Ctrl+C cancels the run; a second
    /// Ctrl+C ends the process.
    /// </summary>
    /// <returns><c>0</c> when every target succeeded (or the arguments are empty, which lists the targets),
    /// <c>1</c> when one did not, <c>2</c> for options without a target, an unknown target name, a
    /// duplicate name or a cycle.</returns>
    public static async Task<int> Run(string[] args, params Target[] targets)
    {
        using var cts = new CancellationTokenSource();
        void OnCancel(object? sender, ConsoleCancelEventArgs e)
        {
            try
            {
                e.Cancel = !cts.IsCancellationRequested;
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Ctrl+C landed while the run was returning: nothing left to cancel.
            }
        }

        Console.CancelKeyPress += OnCancel;
        try
        {
            return await Run(args, Console.Out, cts.Token, targets).ConfigureAwait(false);
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
        }
    }

    internal static async Task<int> Run(string[] args, TextWriter output, CancellationToken ct, params Target[] targets)
    {
        if (Plan(targets, output) is not { } all)
            return 2;

        // Every target reachable from `targets` can be named, in plan order: dependencies first.
        var known = all.Levels.SelectMany(level => level).ToList();
        var names = new Params(args).Targets;
        if (names.Count == 0)
        {
            // Options but no target: a flag placed before the target swallowed it as its value.
            // Fail rather than exit 0 having run nothing.
            if (args.Length > 0)
                output.WriteLine("error: no target named (put target names before options)");

            output.WriteLine("Targets:");
            foreach (var target in known)
            {
                output.WriteLine(target.DependsOn.Length == 0
                    ? $"  {target.Name}"
                    : $"  {target.Name} (depends on: {string.Join(", ", target.DependsOn.Select(d => d.Name))})");
            }

            return args.Length > 0 ? 2 : 0;
        }

        var requested = new List<Target>();
        foreach (var name in names)
        {
            if (known.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } target)
            {
                output.WriteLine($"error: unknown target '{name}' (run with no arguments to list them)");
                return 2;
            }

            requested.Add(target);
        }

        // A subset of a graph that planned cleanly plans cleanly too.
        if (Plan(requested, output) is not { } plan)
            return 2;

        var reports = await Executor.Run(plan, ct).ConfigureAwait(false);
        return Reporter.Write(reports, output);
    }

    static ExecutionPlan? Plan(IReadOnlyList<Target> targets, TextWriter output)
    {
        var result = Planner.Plan(targets);
        var error = result switch
        {
            ExecutionPlan => null,
            DependencyCycle cycle => $"dependency cycle: {string.Join(" -> ", cycle.Path)}",
            DuplicateTargetName duplicate => $"two targets are named '{duplicate.Name}'",
        };
        if (error is not null)
            output.WriteLine($"error: {error}");
        return result.Value as ExecutionPlan;
    }
}
