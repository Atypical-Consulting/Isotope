namespace Isotope;

/// <summary>The target ran and its work returned <see cref="Ok"/>.</summary>
public sealed record Succeeded(TimeSpan Duration);

/// <summary>The target did not run because a dependency did not succeed.</summary>
public sealed record Skipped(string Reason);

/// <summary>The target's work threw an exception.</summary>
public sealed record Crashed(Exception Error);

/// <summary>How a target ended in a run.</summary>
public union TargetOutcome(Succeeded, Skipped, Cancelled, Crashed,
                           ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter, CheckFailed);

/// <summary>The outcome of one target in a run.</summary>
public sealed record TargetReport(Target Target, TargetOutcome Outcome);
