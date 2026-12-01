using System.Globalization;

namespace Isotope;

/// <summary>Prints a run's summary and turns it into a process exit code.</summary>
public static class Reporter
{
    /// <summary>
    /// Writes one ASCII status line per report to <paramref name="output"/>. Under a
    /// <see cref="ToolFailed"/> line come the lines of its <see cref="ToolFailed.OutputTail"/>, indented by
    /// four spaces and written as the tool printed them, so the cause stays next to its target even when
    /// parallel tools interleaved their output. A blank tail adds nothing.
    /// </summary>
    /// <returns><c>0</c> when every outcome is <see cref="Succeeded"/>, otherwise <c>1</c>.</returns>
    public static int Write(IReadOnlyList<TargetReport> reports, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(output);

        var exitCode = 0;
        foreach (var report in reports)
        {
            var name = report.Target.Name;
            var line = report.Outcome switch
            {
                Succeeded s => Invariant($"OK     {name} ({s.Duration.TotalSeconds:F1} s)"),
                Skipped s => $"SKIP   {name}: {s.Reason}",
                Cancelled => $"CANCEL {name}",
                Crashed c => $"CRASH  {name}: {c.Error.GetType().Name}: {c.Error.Message.ReplaceLineEndings(" ")}",
                ToolFailed f => Invariant($"FAIL   {name}: {f.Tool} exited with code {f.ExitCode}"),
                ToolTimedOut t => Invariant($"FAIL   {name}: {t.Tool} timed out after {t.After.TotalSeconds:F0} s"),
                ToolNotFound n => $"FAIL   {name}: {n.Tool} not found",
                MissingParameter m => $"FAIL   {name}: missing parameter '{m.Name}'",
                CheckFailed c => $"FAIL   {name}: {c.Reason?.ReplaceLineEndings(" ")}",
                null => $"CRASH  {name}: no outcome", // default(TargetOutcome): a caller bug, never a pass
            };
            if (report.Outcome.Value is not Succeeded)
                exitCode = 1;
            output.WriteLine(line);
            if (report.Outcome.Value is ToolFailed failed && !string.IsNullOrWhiteSpace(failed.OutputTail))
            {
                foreach (var tailLine in failed.OutputTail.ReplaceLineEndings("\n").Split('\n'))
                    output.WriteLine($"    {tailLine}".TrimEnd());
            }
        }

        return exitCode;
    }

    static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
