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
    public static int Write(IReadOnlyList<TargetReport> reports, TextWriter output) => WriteSummary(reports, output, annotate: false);

    // `annotate`: Annotate follows. GitHub ignores the indent of a tail, so the `::error` line of a nested
    // build would be a second annotation: a prefix makes it plain text. Other commands: #93.
    internal static int WriteSummary(IReadOnlyList<TargetReport> reports, TextWriter output, bool annotate)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(output);

        var exitCode = 0;
        foreach (var report in reports)
        {
            if (report.Outcome.Value is not Succeeded)
                exitCode = 1;
            output.WriteLine(Line(report));
            if (report.Outcome.Value is ToolFailed failed && !string.IsNullOrWhiteSpace(failed.OutputTail))
            {
                foreach (var tailLine in failed.OutputTail.ReplaceLineEndings("\n").Split('\n'))
                {
                    var prefix = annotate && tailLine.TrimStart().StartsWith("::error title=", StringComparison.Ordinal) ? "| " : "";
                    output.WriteLine($"    {prefix}{tailLine}".TrimEnd());
                }
            }
        }

        return exitCode;
    }

    // One GitHub Actions error per failed target, after the summary. GitHub shows 10 errors per step, so a
    // target that is not a cause gets none: a skipped one, or one cancelled with the whole run.
    internal static void Annotate(IReadOnlyList<TargetReport> reports, TextWriter output, bool runCancelled)
    {
        foreach (var report in reports)
        {
            var failed = report.Outcome switch
            {
                Succeeded or Skipped => false,
                Cancelled => !runCancelled,
                Crashed or ToolFailed or ToolTimedOut or ToolNotFound or MissingParameter or CheckFailed => true,
                null => true, // default(TargetOutcome): a caller bug, never a pass
            };
            if (!failed)
                continue;
            var title = Escape(report.Target.Name).Replace(":", "%3A", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
            output.WriteLine($"::error title={title}::{Escape(Line(report))}");
        }

        // `%` first, or it would escape the escapes.
        static string Escape(string text) => text.Replace("%", "%25", StringComparison.Ordinal)
            .Replace("\r", "%0D", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal);
    }

    static string Line(TargetReport report)
    {
        var name = report.Target.Name;
        return report.Outcome switch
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
    }

    static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
