using System.Diagnostics;

namespace Isotope;

/// <summary>Runs an <see cref="ExecutionPlan"/> and reports each target's outcome.</summary>
public static class Executor
{
    internal const string SkipReason = "--skip";

    /// <summary>Runs the plan level by level; targets of a level run in parallel. Reports come in plan order.</summary>
    public static Task<IReadOnlyList<TargetReport>> Run(ExecutionPlan plan, CancellationToken ct = default) =>
        Run(plan, new HashSet<Target>(ReferenceEqualityComparer.Instance), ct);

    // `--skip`: a skipped target does not run, reports Skipped, and counts as succeeded for the targets after it.
    internal static async Task<IReadOnlyList<TargetReport>> Run(ExecutionPlan plan, IReadOnlySet<Target> skip, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var reports = new List<TargetReport>();
        var outcomes = new Dictionary<string, TargetOutcome>(StringComparer.OrdinalIgnoreCase);
        // ponytail: level barrier, switch to per-target scheduling if uneven graphs measurably waste time
        foreach (var level in plan.Levels)
        {
            // Task.Run: an action that blocks before its first await must not hold back its siblings.
            var finished = await Task.WhenAll(level.Select(target => Task.Run(() => RunOne(target, outcomes, skip, ct), CancellationToken.None))).ConfigureAwait(false);
            foreach (var report in finished)
            {
                outcomes[report.Target.Name] = report.Outcome;
            }

            reports.AddRange(finished);
        }
        return reports;
    }

    // Reads only outcomes of earlier levels; Run writes them between levels, never while a level runs.
    private static async Task<TargetReport> RunOne(Target target, Dictionary<string, TargetOutcome> outcomes, IReadOnlySet<Target> skip, CancellationToken ct)
    {
        if (skip.Contains(target))
        {
            return new TargetReport(target, new Skipped(SkipReason));
        }

        if (ct.IsCancellationRequested)
        {
            return new TargetReport(target, new Cancelled());
        }

        var blocker = target.DependsOn.FirstOrDefault(dep => !skip.Contains(dep) && !(outcomes.TryGetValue(dep.Name, out var outcome) && outcome.Value is Succeeded));
        if (blocker is not null)
        {
            return new TargetReport(target, new Skipped($"dependency '{blocker.Name}' did not succeed"));
        }

        var start = Stopwatch.GetTimestamp();
#pragma warning disable CA1031 // converting a user action's exception into Crashed is the specified behaviour
        try
        {
            return new TargetReport(target, Outcome(target, await target.Run(ct).ConfigureAwait(false), start));
        }
        catch (StepFailedException failure)
        {
            // A helper deep in the work ended the target with a step it could not return.
            return new TargetReport(target, Outcome(target, failure.Step, start));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The action honoured the run's token the usual .NET way: a cancellation, not a bug.
            return new TargetReport(target, new Cancelled());
        }
        catch (AggregateException error) when (ct.IsCancellationRequested && OnlyCancellations(error))
        {
            // The same, through a blocking wait (.Wait(), .Result). A real failure alongside it stays Crashed.
            return new TargetReport(target, new Cancelled());
        }
        catch (Exception error)
        {
            return new TargetReport(target, new Crashed(error));
        }
#pragma warning restore CA1031
    }

    private static TargetOutcome Outcome(Target target, Step step, long start) => step switch
    {
        Ok => new Succeeded(Stopwatch.GetElapsedTime(start)),
        Cancelled cancelled => cancelled,
        ToolFailed failed => failed,
        ToolTimedOut timedOut => timedOut,
        ToolNotFound notFound => notFound,
        MissingParameter missing => missing,
        CheckFailed check => check,
        null => new Crashed(new InvalidOperationException($"target '{target.Name}' returned default(Step)")),
    };

    private static bool OnlyCancellations(AggregateException error)
    {
        var inner = error.Flatten().InnerExceptions;
        return inner.Count > 0 && inner.All(exception => exception is OperationCanceledException);
    }
}
