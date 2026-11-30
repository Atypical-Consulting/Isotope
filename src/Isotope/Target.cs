namespace Isotope;

/// <summary>A named unit of build work and the targets it depends on.</summary>
/// <param name="Name">Name used on the command line and in reports.</param>
/// <param name="Run">The work to do. Return a <see cref="Step"/> value; never throw for an expected failure.</param>
/// <param name="DependsOn">Targets that must succeed before this one runs.</param>
public sealed record Target(string Name, Func<CancellationToken, Task<Step>> Run, params Target[] DependsOn);
