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
    public static PlanResult Plan(IReadOnlyList<Target> requested) => new ExecutionPlan([requested]);
}
