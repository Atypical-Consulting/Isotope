namespace Isotope.Tests;

public class PlannerPropertyTests
{
    // Edges only point to lower indices, so every generated graph is acyclic.
    static Target[] RandomDag(Random rng, int size)
    {
        var targets = new Target[size];
        for (var i = 0; i < size; i++)
        {
            var dependencies = Enumerable.Range(0, i)
                .Where(_ => rng.NextDouble() < 0.2)
                .Select(j => targets[j])
                .ToArray();
            targets[i] = new Target($"t{i}", _ => Task.FromResult<Step>(new Ok()), dependencies);
        }
        return targets;
    }

    static string Describe(Target[] targets)
        => string.Join("; ", targets.Select(t => $"{t.Name}->[{string.Join(",", t.DependsOn.Select(d => d.Name))}]"));

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    public async Task Plan_random_dags_respect_dependencies_and_plan_each_reachable_target_once(int seed)
    {
        var rng = new Random(seed);
        for (var run = 0; run < 1_000; run++)
        {
            var targets = RandomDag(rng, rng.Next(1, 30));
            var requested = targets.Where(_ => rng.NextDouble() < 0.3).DefaultIfEmpty(targets[^1]).ToArray();
            var context = $"seed {seed}, run {run}: {Describe(targets)} requested [{string.Join(",", requested.Select(t => t.Name))}]";

            var result = Planner.Plan(requested);
            if (result.Value is not ExecutionPlan plan)
                throw new InvalidOperationException($"expected a plan, got {result.Value} ({context})");

            var level = new Dictionary<string, int>();
            for (var i = 0; i < plan.Levels.Count; i++)
                foreach (var target in plan.Levels[i])
                    level.Add(target.Name, i);  // throws on a target planned twice

            var reachable = new HashSet<string>();
            void Reach(Target t) { if (reachable.Add(t.Name)) foreach (var d in t.DependsOn) Reach(d); }
            foreach (var t in requested) Reach(t);

            await Assert.That(string.Join(",", level.Keys.Order())).IsEqualTo(string.Join(",", reachable.Order())).Because(context);
            foreach (var target in targets.Where(t => reachable.Contains(t.Name)))
            {
                // Exactly one level above the highest dependency: never later than it has to be.
                var expected = target.DependsOn.Length == 0 ? 0 : target.DependsOn.Max(d => level[d.Name]) + 1;
                await Assert.That(level[target.Name]).IsEqualTo(expected).Because(context);
            }
        }
    }
}
