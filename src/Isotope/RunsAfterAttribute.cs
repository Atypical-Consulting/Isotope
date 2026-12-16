namespace Isotope;

/// <summary>
/// Names the targets this <see cref="TargetAttribute"/> method waits for when they are in the same run, without
/// depending on them: they are not added to a run, and their outcome does not matter. It fills
/// <see cref="Target.RunsAfter"/>, as <see cref="AfterAttribute"/> fills <see cref="Target.DependsOn"/>.
/// </summary>
/// <param name="targets">Method names, best written with <see langword="nameof"/>.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RunsAfterAttribute(params string[] targets) : Attribute
{
    /// <summary>The method names, as written.</summary>
    public IReadOnlyList<string> Targets { get; } = targets;
}
