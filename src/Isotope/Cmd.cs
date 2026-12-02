namespace Isotope;

/// <summary>A command described but not started: <see cref="Sh.Run(Cmd, CancellationToken)"/> starts it.</summary>
/// <param name="Tool">The executable to start.</param>
/// <param name="Args">Its arguments, passed verbatim (no quoting): never one command string.</param>
public sealed record Cmd(string Tool, params IReadOnlyList<string> Args);
