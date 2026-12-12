namespace Isotope;

/// <summary>The entry point of a build program.</summary>
public static class Build
{
    /// <summary>
    /// Runs the targets named in <paramref name="args"/> and their dependencies, prints one line per
    /// target (with a failing tool's output tail under it, see <see cref="Reporter.Write"/>) to standard output and returns the process exit code. Usage errors (the <c>error:</c>
    /// lines) go to standard error. Ctrl+C cancels the run; a second Ctrl+C ends the process.
    /// When the environment variable <c>GITHUB_ACTIONS</c> is <c>true</c>, the summary is followed by one
    /// <c>::error</c> line per failed target, which GitHub shows on the run's page.
    /// </summary>
    /// <returns><c>0</c> when every target succeeded (or the arguments are empty or only <c>--help</c>, which lists the targets),
    /// <c>1</c> when one did not, <c>2</c> for options without a target, an unknown target name or a
    /// duplicate name.</returns>
    public static async Task<int> Run(string[] args, params Target[] targets)
    {
        // GitHub sets it to `true` on every runner.
        var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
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
            return await Run(args, Console.Out, Console.Error, annotate, cts.Token, targets).ConfigureAwait(false);
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
        }
    }

    internal static async Task<int> Run(string[] args, TextWriter output, TextWriter error, bool annotate, CancellationToken ct, params Target[] targets)
    {
        if (args is ["--help"])
        {
            args = []; // help is the target list
        }

        if (Plan(targets, error) is not { } all)
        {
            return 2;
        }

        // Every target reachable from `targets` can be named, in plan order: dependencies first.
        var known = all.Levels.SelectMany(level => level).ToList();
        var names = new Params(args).Targets;
        if (names.Count == 0)
        {
            // Options but no target: a flag placed before the target swallowed it as its value.
            // Fail rather than exit 0 having run nothing.
            if (args.Length > 0)
            {
                error.WriteLine("error: no target named (put target names before options, or after --)");
            }

            output.WriteLine("Targets:");
            foreach (var target in known)
            {
                output.WriteLine(target.DependsOn.Count == 0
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
                error.WriteLine($"error: unknown target '{name}' (run with no arguments to list them)");
                return 2;
            }

            requested.Add(target);
        }

        // A subset of a graph that planned cleanly plans cleanly too.
        if (Plan(requested, error) is not { } plan)
        {
            return 2;
        }

        var reports = await Executor.Run(plan, ct).ConfigureAwait(false);
        var exitCode = Reporter.WriteSummary(reports, output, annotate);
        if (annotate)
        {
            Reporter.Annotate(reports, output, ct.IsCancellationRequested);
        }

        return exitCode;
    }

    private static ExecutionPlan? Plan(IReadOnlyList<Target> targets, TextWriter error)
    {
        var result = Planner.Plan(targets);
        var message = result switch
        {
            ExecutionPlan => null,
            DuplicateTargetName duplicate => $"two targets are named '{duplicate.Name}'",
        };
        if (message is not null)
        {
            error.WriteLine($"error: {message}");
        }

        return result.Value as ExecutionPlan;
    }
}
