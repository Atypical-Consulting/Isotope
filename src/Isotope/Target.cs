using System.Runtime.CompilerServices;

namespace Isotope;

/// <summary>A named unit of build work and the targets it depends on.</summary>
/// <param name="Name">Name used on the command line and in reports.</param>
/// <param name="Run">The work to do. Return a <see cref="Step"/> value; never throw for an expected failure, except a <see cref="StepFailedException"/> from a helper that cannot return it.</param>
/// <param name="DependsOn">Targets that must succeed before this one runs.</param>
public sealed record Target(string Name, Func<CancellationToken, Task<Step>> Run, params IReadOnlyList<Target> DependsOn)
{
    /// <summary>
    /// A target whose work is synchronous: <paramref name="Run"/> returns its <see cref="Step"/> directly,
    /// with no <c>Task.FromResult</c>. It is called when the target runs, not when it is built.
    /// </summary>
    /// <param name="Name">Name used on the command line and in reports.</param>
    /// <param name="Run">The work to do. Return a <see cref="Step"/> value; never throw for an expected failure, except a <see cref="StepFailedException"/> from a helper that cannot return it.</param>
    /// <param name="DependsOn">Targets that must succeed before this one runs.</param>
    // Below the other constructor, so `ct => throw ...`, which fits both, is not ambiguous. Same parameter
    // names as that one, so a call with named arguments fits here too.
    [OverloadResolutionPriority(-1)]
    public Target(string Name, Func<CancellationToken, Step> Run, params IReadOnlyList<Target> DependsOn)
        : this(Name, ct => Task.FromResult(Run(ct)), DependsOn)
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

    /// <summary>
    /// Targets this one waits for when they are in the same run, without depending on them: they are not added
    /// to a run because of this one, and their outcome does not matter (a failed or skipped one still lets this
    /// one run). Set it with an object initializer or <c>with</c>; a read-only copy is taken, as for
    /// <see cref="DependsOn"/>, so no ordering cycle can be built either.
    /// </summary>
    public IReadOnlyList<Target> RunsAfter
    {
        get;
        init => field = [.. value ?? throw new ArgumentNullException(nameof(value))];
    } = [];
}
