using System.Runtime.CompilerServices;

namespace Isotope;

/// <summary>
/// A build written as a class: a method with <see cref="TargetAttribute"/> is a target. The class must be
/// <see langword="partial"/>, because the generator in the Isotope package writes <see cref="Declare"/> for it.
/// </summary>
/// <param name="args">The program's arguments: target names, then options, as <see cref="Params"/> reads them.</param>
public abstract class IsotopeBuild(string[] args)
{
    private readonly Params options = new(args);

    /// <summary>Written by the generator: one <see cref="Target"/> per <see cref="TargetAttribute"/> method.</summary>
    protected abstract IReadOnlyList<Target> Declare();

    /// <summary>The targets of the class, dependencies first: always the same list. Reading it runs no target.</summary>
    public IReadOnlyList<Target> Targets => LazyInitializer.EnsureInitialized(ref field, Declare);

    /// <summary>The program's arguments.</summary>
    public IReadOnlyList<string> Args { get; } = [.. args];

    /// <summary>
    /// Runs the targets named in <see cref="Args"/> as <see cref="Build.Run(string[], Target[])"/> does, and
    /// returns the same exit code.
    /// </summary>
    public Task<int> Run() => Build.Run([.. Args], [.. Targets]);

    /// <summary>
    /// The option named after the property that calls it, in kebab case (<c>Configuration</c> reads
    /// <c>--configuration</c>, else <c>ISOTOPE_CONFIGURATION</c>), else <paramref name="fallback"/>.
    /// </summary>
    /// <param name="fallback">The value when the option and its environment variable have none.</param>
    /// <param name="name">
    /// Filled by the compiler with the name of the calling property. Pass it when calling from anywhere else.
    /// </param>
    protected string Option(string fallback, [CallerMemberName] string name = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        return options.Get(Kebab.From(name), fallback);
    }

    /// <summary>
    /// Reads a required option, as <see cref="Params.Require"/> does: returns <see langword="null"/> and fills
    /// <paramref name="value"/>, or returns the step to report.
    /// </summary>
    /// <param name="name">The option's name, without <c>--</c>.</param>
    /// <param name="value">The value, or an empty string when it is missing.</param>
    protected MissingParameter? Require(string name, out string value) => options.Require(name, out value);
}
