namespace Isotope;

/// <summary>
/// Ends a target with <see cref="Step"/> from anywhere in its work, however deep the call that failed: the
/// executor reports the step's outcome (a <see cref="ToolFailed"/> as <see cref="ToolFailed"/>, never
/// <see cref="Crashed"/>), whatever the target returns.
/// </summary>
/// <remarks>Return the step where the target itself fails; throw this only from a helper that cannot return it.</remarks>
#pragma warning disable CA1032 // the standard constructors: an exception without a failed step means nothing here
public sealed class StepFailedException : Exception
#pragma warning restore CA1032
{
    /// <summary>Carries <paramref name="step"/>, which must be a failure.</summary>
    /// <exception cref="ArgumentException"><paramref name="step"/> is <see cref="Ok"/> or <c>default(Step)</c>.</exception>
    public StepFailedException(Step step)
        : base(step.Value is null or Ok ? throw new ArgumentException("A failed step is needed, not Ok or default(Step).", nameof(step)) : step.Value.ToString())
    {
        Step = step;
    }

    /// <summary>The failure the target ends with.</summary>
    public Step Step { get; }
}
