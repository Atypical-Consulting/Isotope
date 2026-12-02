using System.Runtime.CompilerServices;

namespace Isotope;

/// <summary>A named unit of build work and the targets it depends on.</summary>
/// <param name="Name">Name used on the command line and in reports.</param>
/// <param name="Run">The work to do. Return a <see cref="Step"/> value; never throw for an expected failure.</param>
/// <param name="DependsOn">Targets that must succeed before this one runs.</param>
public sealed record Target(string Name, Func<CancellationToken, Task<Step>> Run, params IReadOnlyList<Target> DependsOn)
{
    /// <summary>
    /// A target whose work is synchronous: <paramref name="run"/> returns its <see cref="Step"/> directly,
    /// with no <c>Task.FromResult</c>. It is called when the target runs, not when it is built.
    /// </summary>
    /// <param name="name">Name used on the command line and in reports.</param>
    /// <param name="run">The work to do. Return a <see cref="Step"/> value; never throw for an expected failure.</param>
    /// <param name="dependsOn">Targets that must succeed before this one runs.</param>
    // Below the other constructor, so `ct => throw ...`, which fits both, is not ambiguous.
    [OverloadResolutionPriority(-1)]
    public Target(string name, Func<CancellationToken, Step> run, params IReadOnlyList<Target> dependsOn)
        : this(name, ct => Task.FromResult(run(ct)), dependsOn)
    {
    }

    /// <summary>
    /// Targets that must succeed before this one runs: a read-only copy taken when the target is built
    /// (or set through <c>with</c>), so changing the collection passed in changes nothing. A target can
    /// therefore only depend on targets that already exist, and no dependency cycle can be built.
    /// </summary>
    public IReadOnlyList<Target> DependsOn
    {
        get;
        init => field = [.. value ?? throw new ArgumentNullException(nameof(value))];
    } = [.. DependsOn ?? throw new ArgumentNullException(nameof(DependsOn))];
}
