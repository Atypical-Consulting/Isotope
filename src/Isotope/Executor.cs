using System.Diagnostics;

namespace Isotope;

/// <summary>Runs an <see cref="ExecutionPlan"/> and reports each target's outcome.</summary>
public static class Executor
{
    /// <summary>Runs the plan level by level; targets of a level run in parallel. Reports come in plan order.</summary>
    public static async Task<IReadOnlyList<TargetReport>> Run(ExecutionPlan plan, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var reports = new List<TargetReport>();
        // ponytail: level barrier, switch to per-target scheduling if uneven graphs measurably waste time
        foreach (var level in plan.Levels)
            reports.AddRange(await Task.WhenAll(level.Select(target => RunOne(target, ct))).ConfigureAwait(false));
        return reports;
    }

    static async Task<TargetReport> RunOne(Target target, CancellationToken ct)
    {
        var start = Stopwatch.GetTimestamp();
        var step = await target.Run(ct).ConfigureAwait(false);
        TargetOutcome outcome = step switch
        {
            Ok => new Succeeded(Stopwatch.GetElapsedTime(start)),
            Cancelled cancelled => cancelled,
            ToolFailed failed => failed,
            ToolTimedOut timedOut => timedOut,
            ToolNotFound notFound => notFound,
            MissingParameter missing => missing,
        };
        return new TargetReport(target, outcome);
    }
}
