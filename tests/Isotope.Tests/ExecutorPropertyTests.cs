using System.Collections.Concurrent;

namespace Isotope.Tests;

public class ExecutorPropertyTests
{
    private static Task<Step> Act(string result) => result switch
    {
        "Ok" => Task.FromResult<Step>(new Ok()),
        "ToolFailed" => Task.FromResult<Step>(new ToolFailed("tool", 1, "")),
        "ToolTimedOut" => Task.FromResult<Step>(new ToolTimedOut("tool", TimeSpan.FromSeconds(1))),
        "ToolNotFound" => Task.FromResult<Step>(new ToolNotFound("tool")),
        "MissingParameter" => Task.FromResult<Step>(new MissingParameter("param")),
        "CheckFailed" => Task.FromResult<Step>(new CheckFailed("check")),
        "Cancelled" => Task.FromResult<Step>(new Cancelled()),
        // A crash while the run's token is not cancelled; Cancelled once it is.
        "ThrowCanceled" => throw new OperationCanceledException("own timeout"),
        "ThrowAggregateCanceled" => throw new AggregateException(new OperationCanceledException("own timeout")),
        _ => throw new InvalidOperationException("boom"),
    };

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    public async Task Run_random_graphs_and_results_target_runs_only_if_all_dependencies_Succeeded(int seed)
    {
        // What each action does, chosen up-front: actions run concurrently and Random is not thread-safe.
        string[] results = ["Ok", "Ok", "Ok", "Ok", "Ok", "Ok", "ToolFailed", "ToolTimedOut", "ToolNotFound", "MissingParameter", "CheckFailed", "Cancelled", "Throw", "ThrowCanceled", "ThrowAggregateCanceled"];
        var rng = new Random(seed);
        for (var run = 0; run < 200; run++)
        {
            var size = rng.Next(1, 20);
            var chosen = new string[size];
            var ran = new ConcurrentBag<string>();
            var targets = new Target[size];
            for (var i = 0; i < size; i++)
            {
                // Edges only point to lower indices, so every graph is acyclic.
                var dependencies = Enumerable.Range(0, i).Where(_ => rng.NextDouble() < 0.2).Select(j => targets[j]).ToArray();
                var name = $"t{i}";
                var result = chosen[i] = results[rng.Next(results.Length)];
                targets[i] = new Target(name, _ => { ran.Add(name); return Act(result); }, dependencies);
            }
            var context = $"seed {seed}, run {run}: " + string.Join("; ", targets.Select((t, i) =>
                $"{t.Name}={chosen[i]}->[{string.Join(",", t.DependsOn.Select(d => d.Name))}]"));

            if (Planner.Plan(targets).Value is not ExecutionPlan plan)
            {
                throw new InvalidOperationException($"expected a plan ({context})");
            }

            var reports = await Executor.Run(plan);

            await Assert.That(string.Join(",", reports.Select(r => r.Target.Name)))
                .IsEqualTo(string.Join(",", plan.Levels.SelectMany(l => l).Select(t => t.Name))).Because(context);

            var outcome = reports.ToDictionary(r => r.Target.Name, r => ExecutorTests.CaseName(r.Outcome));
            for (var i = 0; i < size; i++)
            {
                var target = targets[i];
                var allDependenciesSucceeded = target.DependsOn.All(d => outcome[d.Name] == "Succeeded");
                var expected = !allDependenciesSucceeded ? "Skipped"
                    : chosen[i] switch { "Ok" => "Succeeded", "Throw" or "ThrowCanceled" or "ThrowAggregateCanceled" => "Crashed", var other => other };

                await Assert.That(ran.Contains(target.Name)).IsEqualTo(allDependenciesSucceeded).Because($"{target.Name} ran ({context})");
                await Assert.That(outcome[target.Name]).IsEqualTo(expected).Because($"{target.Name} outcome ({context})");
            }
        }
    }

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    [Timeout(60_000)]
    public async Task Run_random_graphs_cancelled_by_one_target_cancel_every_later_level(int seed, CancellationToken cancellationToken)
    {
        var cancelledBeforeALaterLevel = 0;
        string[] results = ["Ok", "Ok", "Ok", "Ok", "Ok", "Ok", "ToolFailed", "Cancelled", "Throw", "ThrowCanceled", "ThrowAggregateCanceled"];
        var rng = new Random(seed);
        for (var run = 0; run < 200; run++)
        {
            var size = rng.Next(1, 20);
            var canceller = rng.Next(size);
            var chosen = new string[size];
            var ran = new ConcurrentBag<string>();
            var targets = new Target[size];
            using var cts = new CancellationTokenSource();
            for (var i = 0; i < size; i++)
            {
                var dependencies = Enumerable.Range(0, i).Where(_ => rng.NextDouble() < 0.2).Select(j => targets[j]).ToArray();
                var name = $"t{i}";
                if (i == canceller)
                {
                    chosen[i] = "Cancel";
                    // Cancels the run, then honours the token the usual .NET way.
                    targets[i] = new Target(name, ct => { ran.Add(name); cts.Cancel(); ct.ThrowIfCancellationRequested(); return Act("Ok"); }, dependencies);
                    continue;
                }
                var result = chosen[i] = results[rng.Next(results.Length)];
                targets[i] = new Target(name, _ => { ran.Add(name); return Act(result); }, dependencies);
            }
            var context = $"seed {seed}, run {run}, canceller t{canceller}: " + string.Join("; ", targets.Select((t, i) =>
                $"{t.Name}={chosen[i]}->[{string.Join(",", t.DependsOn.Select(d => d.Name))}]"));

            if (Planner.Plan(targets).Value is not ExecutionPlan plan)
            {
                throw new InvalidOperationException($"expected a plan ({context})");
            }

            var level = new Dictionary<string, int>();
            for (var l = 0; l < plan.Levels.Count; l++)
            {
                foreach (var t in plan.Levels[l])
                {
                    level[t.Name] = l;
                }
            }

            var reports = await Executor.Run(plan, cts.Token).WaitAsync(cancellationToken);

            await Assert.That(string.Join(",", reports.Select(r => r.Target.Name)))
                .IsEqualTo(string.Join(",", plan.Levels.SelectMany(l => l).Select(t => t.Name))).Because(context);
            var outcome = reports.ToDictionary(r => r.Target.Name, r => ExecutorTests.CaseName(r.Outcome));
            var cancelLevel = cts.IsCancellationRequested ? level[$"t{canceller}"] : int.MaxValue;
            if (cancelLevel < plan.Levels.Count - 1)
            {
                cancelledBeforeALaterLevel++;
            }

            for (var i = 0; i < size; i++)
            {
                var target = targets[i];
                var allDependenciesSucceeded = target.DependsOn.All(d => outcome[d.Name] == "Succeeded");
                var expected = !allDependenciesSucceeded ? "Skipped"
                    : chosen[i] switch { "Cancel" => "Cancelled", "Ok" => "Succeeded", "Throw" or "ThrowCanceled" or "ThrowAggregateCanceled" => "Crashed", var other => other };
                var because = $"{target.Name} ({context})";

                if (level[target.Name] > cancelLevel)
                {
                    await Assert.That(outcome[target.Name]).IsEqualTo("Cancelled").Because(because);
                    await Assert.That(ran.Contains(target.Name)).IsFalse().Because(because);
                }
                else if (level[target.Name] == cancelLevel && i != canceller)
                {
                    // A sibling races the cancel: its own outcome, or Cancelled if it started (or threw) after it.
                    await Assert.That(outcome[target.Name] == expected || outcome[target.Name] == "Cancelled").IsTrue()
                        .Because($"{outcome[target.Name]}, expected {expected} or Cancelled: {because}");
                }
                else
                {
                    await Assert.That(outcome[target.Name]).IsEqualTo(expected).Because(because);
                    await Assert.That(ran.Contains(target.Name)).IsEqualTo(allDependenciesSucceeded).Because($"ran: {because}");
                }
            }
        }

        // The strong assertions above only bite when a cancel lands before a later level.
        await Assert.That(cancelledBeforeALaterLevel).IsGreaterThan(50).Because($"seed {seed}: runs cancelled before a later level");
    }
}
