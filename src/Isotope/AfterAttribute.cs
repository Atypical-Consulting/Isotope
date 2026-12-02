namespace Isotope;

/// <summary>Names the targets that must succeed before this <see cref="TargetAttribute"/> method runs.</summary>
/// <param name="targets">Method names, best written with <see langword="nameof"/>.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AfterAttribute(params string[] targets) : Attribute
{
    /// <summary>The method names, as written.</summary>
    public IReadOnlyList<string> Targets { get; } = targets;
}
