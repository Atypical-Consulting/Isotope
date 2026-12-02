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

    // `annotate`: GitHub Actions reads the output.
    internal static int WriteSummary(IReadOnlyList<TargetReport> reports, TextWriter output, bool annotate)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(output);

        var exitCode = 0;
        foreach (var report in reports)
        {
            if (report.Outcome.Value is not Succeeded)
                exitCode = 1;
            output.WriteLine(Show(Line(report)));
            if (report.Outcome.Value is ToolFailed failed && !string.IsNullOrWhiteSpace(failed.OutputTail))
            {
                foreach (var tailLine in Show(failed.OutputTail).ReplaceLineEndings("\n").Split('\n'))
                    output.WriteLine($"    {tailLine}".TrimEnd());
            }
        }

        return exitCode;

        string Show(string text) => annotate ? string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(Disarm)) : text;
    }

    // GitHub obeyed the orders of a tool when it printed them: the copy in the summary is plain text. GitHub
    // reads `::name` at the start of a line, after any white space, and `##[name]` anywhere in a line
    // (actions/runner, ActionCommand.TryParseV2 and TryParse).
    static string Disarm(string line)
    {
        var start = line.TrimStart();

        // A tool that writes to its own writer was never read live, so this copy may be what hides the secret.
        if (start.StartsWith("::add-mask", StringComparison.OrdinalIgnoreCase) || line.Contains("##[add-mask", StringComparison.OrdinalIgnoreCase))
            return line;

        // A prefix does not stop `##[`. The runner itself writes `##[\` to stop one.
        var text = line.Replace("##[", "##[\\", StringComparison.Ordinal);
        return start.StartsWith("::", StringComparison.Ordinal) ? $"| {text}" : text;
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
