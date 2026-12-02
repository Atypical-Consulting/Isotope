namespace Isotope;

/// <summary>The work was cancelled before or while it ran.</summary>
public sealed record Cancelled;

/// <summary>A tool exited with a non-zero code.</summary>
public sealed record ToolFailed(string Tool, int ExitCode, string OutputTail);

/// <summary>A tool ran longer than its timeout and was killed.</summary>
public sealed record ToolTimedOut(string Tool, TimeSpan After);

/// <summary>A tool could not be started because its executable was not found.</summary>
public sealed record ToolNotFound(string Tool);

/// <summary>A required parameter had no value.</summary>
public sealed record MissingParameter(string Name);

/// <summary>A check failed, in the target's own code or before a tool was started; no tool exited.</summary>
public sealed record CheckFailed(string Reason);

/// <summary>What a target's work returns.</summary>
public union Step(Ok, Cancelled, ToolFailed, ToolTimedOut, ToolNotFound, MissingParameter, CheckFailed);
