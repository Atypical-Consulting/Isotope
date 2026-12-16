namespace Isotope;

/// <summary>Targets grouped into levels; every target of a level may run concurrently.</summary>
public sealed record ExecutionPlan(IReadOnlyList<IReadOnlyList<Target>> Levels);

/// <summary>Two different targets share a name.</summary>
public sealed record DuplicateTargetName(string Name);

// No cycle case: Target copies its dependencies when built, so a target can only depend on targets
// that already exist (#8).
/// <summary>What planning returns.</summary>
public union PlanResult(ExecutionPlan, DuplicateTargetName);

/// <summary>Turns requested targets into an <see cref="ExecutionPlan"/>.</summary>
public static class Planner
{
    /// <summary>
    /// Plans <paramref name="requested"/> and all their transitive dependencies. A target is placed one level
    /// above its highest dependency, and above every target of its <see cref="Target.RunsAfter"/> that is in
    /// the plan.
    /// </summary>
    /// <remarks>Target names compare case-insensitively, as they do on the command line.</remarks>
    public static PlanResult Plan(IReadOnlyList<Target> requested) =>
        Plan(requested, new HashSet<Target>(ReferenceEqualityComparer.Instance));

    // `--skip`: a skipped target is planned, but not the dependencies it alone brings in.
    internal static PlanResult Plan(IReadOnlyList<Target> requested, IReadOnlySet<Target> skip)
    {
        var walk = new Walk(skip);
        foreach (var target in requested)
        {
            walk.Collect(target);
            if (walk.Error is { } error)
            {
                return error;
            }
        }

        // Only now is it known which RunsAfter targets are in the plan.
        foreach (var target in walk.Order)
        {
            walk.Level(target);
        }

        return new ExecutionPlan(walk.Order
            .GroupBy(target => walk.Levels[target])
            .OrderBy(group => group.Key)
            .Select(IReadOnlyList<Target> (group) => [.. group])
            .ToList());
    }

    // ponytail: no cycle check. Target copies DependsOn and RunsAfter, so a loop needs reflection on a backing
    // field, and would then overflow the stack; add an in-progress set if that ever becomes reachable.
    // ponytail: recursive DFS, one stack frame per edge; a chain thousands of targets deep would overflow the
    // stack. Switch to an explicit stack if generated graphs ever get that deep.
    // Depth-first through dependencies; `Order` is post-order, so targets inside a level keep a deterministic
    // first-completed order. A target's level is one above its highest dependency or planned RunsAfter target.
    private sealed class Walk(IReadOnlySet<Target> skip)
    {
        // Reference identity: a target reached through several paths is planned once.
        public Dictionary<Target, int> Levels { get; } = new(ReferenceEqualityComparer.Instance);
        public List<Target> Order { get; } = [];
        public PlanResult? Error { get; private set; }

        private readonly HashSet<Target> planned = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, Target> byName = new(StringComparer.OrdinalIgnoreCase);

        public void Collect(Target target)
        {
            if (Error is not null || planned.Contains(target))
            {
                return;
            }

            if (byName.TryGetValue(target.Name, out var other) && !ReferenceEquals(other, target))
            {
                Error = new DuplicateTargetName(target.Name);
                return;
            }

            byName[target.Name] = target;
            planned.Add(target);
            foreach (var dependency in skip.Contains(target) ? [] : target.DependsOn)
            {
                Collect(dependency);
            }

            if (Error is null)
            {
                Order.Add(target);
            }
        }

        public int Level(Target target)
        {
            if (Levels.TryGetValue(target, out var known))
            {
                return known;
            }

            var level = 0;
            foreach (var before in target.DependsOn.Concat(target.RunsAfter).Where(planned.Contains))
            {
                level = Math.Max(level, Level(before) + 1);
            }

            Levels[target] = level;
            return level;
        }
    }
}
