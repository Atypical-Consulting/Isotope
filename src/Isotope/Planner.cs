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
    public static PlanResult Plan(IReadOnlyList<Target> requested)
    {
        ArgumentNullException.ThrowIfNull(requested);

        // Reference identity: a target reached through several paths is planned once.
        var levels = new Dictionary<Target, int>(ReferenceEqualityComparer.Instance);
        var order = new List<Target>();
        foreach (var target in requested)
            Visit(target, levels, order);

        return new ExecutionPlan(order
            .GroupBy(target => levels[target])
            .OrderBy(group => group.Key)
            .Select(IReadOnlyList<Target> (group) => [.. group])
            .ToList());
    }

    // Depth-first; a target's level is one above its highest dependency. `order` is post-order,
    // so targets inside a level keep a deterministic first-completed order.
    static int Visit(Target target, Dictionary<Target, int> levels, List<Target> order)
    {
        if (levels.TryGetValue(target, out var known))
            return known;

        var level = 0;
        foreach (var dependency in target.DependsOn)
            level = Math.Max(level, Visit(dependency, levels, order) + 1);

        levels[target] = level;
        order.Add(target);
        return level;
    }
}
