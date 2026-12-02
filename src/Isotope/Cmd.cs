namespace Isotope;

/// <summary>A command described but not started: <see cref="Sh.Run(Cmd, CancellationToken)"/> starts it.</summary>
/// <param name="Tool">The executable to start.</param>
/// <param name="Args">Its arguments, passed verbatim (no quoting): never one command string.</param>
public sealed record Cmd(string Tool, params IReadOnlyList<string> Args)
{
    /// <summary>
    /// The arguments: a read-only copy taken when the command is built (or set through <c>with</c>), so
    /// changing the list passed in changes nothing.
    /// </summary>
    public IReadOnlyList<string> Args
    {
        get;
        init => field = [.. value ?? throw new ArgumentNullException(nameof(value))];
    } = [.. Args ?? throw new ArgumentNullException(nameof(Args))];
}
