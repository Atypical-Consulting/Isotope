namespace Isotope;

/// <summary>Targets grouped into levels; every target of a level may run concurrently.</summary>
public sealed record ExecutionPlan(IReadOnlyList<IReadOnlyList<Target>> Levels);

/// <summary>The dependency graph loops back on itself.</summary>
/// <param name="Path">Target names along the loop, the first repeated at the end.</param>
public sealed record DependencyCycle(IReadOnlyList<string> Path);

/// <summary>Two different targets share a name.</summary>
public sealed record DuplicateTargetName(string Name);

/// <summary>What planning returns.</summary>
public union PlanResult(ExecutionPlan, DependencyCycle, DuplicateTargetName);

/// <summary>Turns requested targets into an <see cref="ExecutionPlan"/>.</summary>
public static class Planner
{
    /// <summary>Plans <paramref name="requested"/> and all their transitive dependencies.</summary>
    /// <remarks>Target names compare case-insensitively, as they do on the command line.</remarks>
    public static PlanResult Plan(IReadOnlyList<Target> requested)
    {
        var walk = new Walk();
        foreach (var target in requested)
        {
            walk.Visit(target);
            if (walk.Error is { } error)
                return error;
        }

        return new ExecutionPlan(walk.Order
            .GroupBy(target => walk.Levels[target])
            .OrderBy(group => group.Key)
            .Select(IReadOnlyList<Target> (group) => [.. group])
            .ToList());
    }

    // ponytail: recursive DFS, one stack frame per dependency edge; a chain thousands of targets deep
    // would overflow the stack. Switch to an explicit stack if generated graphs ever get that deep.
    // Depth-first; a target's level is one above its highest dependency. `Order` is post-order,
    // so targets inside a level keep a deterministic first-completed order.
    sealed class Walk
    {
        // Reference identity: a target reached through several paths is planned once.
        public Dictionary<Target, int> Levels { get; } = new(ReferenceEqualityComparer.Instance);
        public List<Target> Order { get; } = [];
        public PlanResult? Error { get; private set; }

        readonly Dictionary<string, Target> byName = new(StringComparer.OrdinalIgnoreCase);
        readonly List<Target> path = [];

        public int Visit(Target target)
        {
            if (Levels.TryGetValue(target, out var known))
                return known;

            var loopStart = path.FindIndex(onPath => ReferenceEquals(onPath, target));
            if (loopStart >= 0)
            {
                Error = new DependencyCycle([.. path.Skip(loopStart).Select(t => t.Name), target.Name]);
                return 0;
            }

            if (byName.TryGetValue(target.Name, out var other) && !ReferenceEquals(other, target))
            {
                Error = new DuplicateTargetName(target.Name);
                return 0;
            }

            byName[target.Name] = target;
            path.Add(target);

            var level = 0;
            foreach (var dependency in target.DependsOn)
            {
                level = Math.Max(level, Visit(dependency) + 1);
                if (Error is not null)
                    return 0;
            }

            path.RemoveAt(path.Count - 1);
            Levels[target] = level;
            Order.Add(target);
            return level;
        }
    }
}
