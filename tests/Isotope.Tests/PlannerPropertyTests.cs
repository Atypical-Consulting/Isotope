namespace Isotope.Tests;

public class PlannerPropertyTests
{
    private static Target T(string name, Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    // Edges only point to lower indices, so every generated graph is acyclic.
    private static Target[] RandomDag(Random rng, int size) => RandomDag(rng, size, out _);

    // Also hands back the array each target was built from, so a property can change it afterwards.
    private static Target[] RandomDag(Random rng, int size, out Target[][] arrays)
    {
        var targets = new Target[size];
        arrays = new Target[size][];
        for (var i = 0; i < size; i++)
        {
            arrays[i] = Enumerable.Range(0, i)
                .Where(_ => rng.NextDouble() < 0.2)
                .Select(j => targets[j])
                .ToArray();
            targets[i] = T($"target{i}", arrays[i]);
        }
        return targets;
    }

    private static string Shape(PlanResult result) => result switch
    {
        ExecutionPlan plan => string.Join(" / ", plan.Levels.Select(level => string.Join(",", level.Select(t => t.Name)))),
        DuplicateTargetName duplicate => $"duplicate {duplicate.Name}",
    };

    // Never the same spelling: an exact-case duplicate is covered by PlannerTests.
    private static string RandomCase(Random rng, string name)
    {
        var variant = string.Concat(name.Select(c => rng.Next(2) == 0 ? char.ToUpperInvariant(c) : c));
        return variant == name ? name.ToUpperInvariant() : variant;
    }

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    public async Task Plan_random_back_edges_written_after_construction_change_nothing(int seed)
    {
        var rng = new Random(seed);
        for (var run = 0; run < 1_000; run++)
        {
            var targets = RandomDag(rng, rng.Next(1, 30), out var arrays);
            var before = Shape(Planner.Plan(targets));

            // Point dependency slots at the target itself or a later one: each would close a loop.
            var edges = new List<string>();
            for (var i = 0; i < arrays.Length; i++)
            {
                for (var slot = 0; slot < arrays[i].Length; slot++)
                {
                    if (rng.NextDouble() < 0.5)
                    {
                        arrays[i][slot] = targets[rng.Next(i, targets.Length)];
                        edges.Add($"{targets[i].Name}->{arrays[i][slot].Name}");
                    }
                }
            }

            await Assert.That(Shape(Planner.Plan(targets))).IsEqualTo(before)
                .Because($"seed {seed}, run {run}: back-edges [{string.Join(",", edges)}]");
        }
    }

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    public async Task Plan_random_case_variant_name_gives_DuplicateTargetName(int seed)
    {
        var rng = new Random(seed);
        for (var run = 0; run < 1_000; run++)
        {
            var targets = RandomDag(rng, rng.Next(1, 30));
            var original = targets[rng.Next(targets.Length)];
            var impostor = T(RandomCase(rng, original.Name), [.. targets.Where(_ => rng.NextDouble() < 0.2)]);
            Target[] requested = rng.Next(2) == 0 ? [targets[^1], original, impostor] : [impostor, targets[^1], original];
            var context = $"seed {seed}, run {run}: {Describe(targets)}; impostor {impostor.Name}, requested [{string.Join(",", requested.Select(t => t.Name))}]";

            var result = Planner.Plan(requested);

            await Assert.That(result.Value is DuplicateTargetName duplicate
                    && string.Equals(duplicate.Name, original.Name, StringComparison.OrdinalIgnoreCase))
                .IsTrue().Because($"{Shape(result)} ({context})");
        }
    }

    private static string Describe(Target[] targets)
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
            {
                throw new InvalidOperationException($"expected a plan, got {result.Value} ({context})");
            }

            var level = new Dictionary<string, int>();
            for (var i = 0; i < plan.Levels.Count; i++)
            {
                foreach (var target in plan.Levels[i])
                {
                    level.Add(target.Name, i);  // throws on a target planned twice
                }
            }

            var reachable = new HashSet<string>();
            void Reach(Target t) { if (reachable.Add(t.Name))
                {
                    foreach (var d in t.DependsOn)
                    {
                        Reach(d);
                    }
                }
            }
            foreach (var t in requested)
            {
                Reach(t);
            }

            await Assert.That(string.Join(",", level.Keys.Order())).IsEqualTo(string.Join(",", reachable.Order())).Because(context);
            foreach (var target in targets.Where(t => reachable.Contains(t.Name)))
            {
                // Exactly one level above the highest dependency: never later than it has to be.
                var expected = target.DependsOn.Count == 0 ? 0 : target.DependsOn.Max(d => level[d.Name]) + 1;
                await Assert.That(level[target.Name]).IsEqualTo(expected).Because(context);
            }
        }
    }

    [Test]
    [Arguments(42)]
    [Arguments(2026)]
    public async Task Plan_random_RunsAfter_edges_order_planned_targets_and_add_none(int seed)
    {
        var rng = new Random(seed);
        for (var run = 0; run < 1_000; run++)
        {
            // Dependencies and RunsAfter both point to lower indices, as built targets can only do.
            var size = rng.Next(1, 30);
            var targets = new Target[size];
            for (var i = 0; i < size; i++)
            {
                targets[i] = T($"target{i}", [.. Enumerable.Range(0, i).Where(_ => rng.NextDouble() < 0.15).Select(j => targets[j])])
                    with { RunsAfter = [.. Enumerable.Range(0, i).Where(_ => rng.NextDouble() < 0.15).Select(j => targets[j])] };
            }

            var requested = targets.Where(_ => rng.NextDouble() < 0.3).DefaultIfEmpty(targets[^1]).ToArray();
            var context = $"seed {seed}, run {run}: {Describe(targets)} waits {string.Join("; ", targets.Select(t => $"{t.Name}~>[{string.Join(",", t.RunsAfter.Select(d => d.Name))}]"))} requested [{string.Join(",", requested.Select(t => t.Name))}]";

            if (Planner.Plan(requested).Value is not ExecutionPlan plan)
            {
                throw new InvalidOperationException($"expected a plan ({context})");
            }

            var level = new Dictionary<string, int>();
            for (var i = 0; i < plan.Levels.Count; i++)
            {
                foreach (var target in plan.Levels[i])
                {
                    level.Add(target.Name, i);
                }
            }

            // RunsAfter adds nothing: the plan is the dependency closure.
            var reachable = new HashSet<string>();
            void Reach(Target t)
            {
                if (reachable.Add(t.Name))
                {
                    foreach (var d in t.DependsOn)
                    {
                        Reach(d);
                    }
                }
            }

            foreach (var t in requested)
            {
                Reach(t);
            }

            await Assert.That(string.Join(",", level.Keys.Order())).IsEqualTo(string.Join(",", reachable.Order())).Because(context);
            foreach (var target in targets.Where(t => reachable.Contains(t.Name)))
            {
                // Exactly one level above the highest dependency or planned RunsAfter target.
                var before = target.DependsOn.Concat(target.RunsAfter.Where(t => reachable.Contains(t.Name))).ToList();
                var expected = before.Count == 0 ? 0 : before.Max(d => level[d.Name]) + 1;
                await Assert.That(level[target.Name]).IsEqualTo(expected).Because(context);
            }
        }
    }
}
