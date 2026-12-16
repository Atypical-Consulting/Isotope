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
    public static int Write(IReadOnlyList<TargetReport> reports, TextWriter output) =>
        WriteSummary(reports, output, annotate: false, new HashSet<Target>(ReferenceEqualityComparer.Instance));

    // `annotate`: GitHub Actions reads the output.
    // `skip`: the targets --skip named, whose Skipped is asked for, not a failure.
    internal static int WriteSummary(IReadOnlyList<TargetReport> reports, TextWriter output, bool annotate, IReadOnlySet<Target> skip)
    {
        ArgumentNullException.ThrowIfNull(reports);
        ArgumentNullException.ThrowIfNull(output);

        var exitCode = 0;
        foreach (var report in reports)
        {
            if (report.Outcome.Value is not Succeeded && !skip.Contains(report.Target))
            {
                exitCode = 1;
            }

            output.WriteLine(Show(Line(report)));
            if (report.Outcome.Value is ToolFailed failed && !string.IsNullOrWhiteSpace(failed.OutputTail))
            {
                foreach (var tailLine in Show(failed.OutputTail).ReplaceLineEndings("\n").Split('\n'))
                {
                    output.WriteLine($"    {tailLine}".TrimEnd());
                }
            }
        }

        return exitCode;

        string Show(string text) => annotate ? string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(Disarm)) : text;
    }

    // GitHub obeyed the orders of a tool when it printed them: the copy in the summary is plain text. GitHub
    // reads `::name` at the start of a line, after any white space, and `##[name]` anywhere in a line
    // (actions/runner, ActionCommand.TryParseV2 and TryParse).
    private static string Disarm(string line)
    {
        // A mask stays an order: when a tool writes to its own writer, GitHub never read it live, and this copy
        // is what hides the secret. GitHub may then hide text a tool masked between `::stop-commands::` lines.
        var prefix = "";
        var start = line.TrimStart();
        if (start.StartsWith("::", StringComparison.Ordinal))
        {
            if (IsMask(start[2..], "::"))
            {
                return line;
            }

            prefix = "| ";
        }

        // GitHub reads the first `##[` only, and no prefix stops it. The runner itself writes `##[\` to stop one.
        var first = line.IndexOf("##[", StringComparison.Ordinal);
        return first >= 0 && IsMask(line[(first + 3)..], "]")
            ? prefix + line
            : prefix + line.Replace("##[", "##[\\", StringComparison.Ordinal);

        static bool IsMask(string order, string end) =>
            order.IndexOf(end, StringComparison.Ordinal) is >= 0 and var length
            && order[..length].Split(' ')[0].Equals("add-mask", StringComparison.OrdinalIgnoreCase);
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
            {
                continue;
            }

            var title = Escape(report.Target.Name).Replace(":", "%3A", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
            output.WriteLine($"::error title={title}::{Escape(Line(report))}");
        }

        // `%` first, or it would escape the escapes.
        static string Escape(string text) => text.Replace("%", "%25", StringComparison.Ordinal)
            .Replace("\r", "%0D", StringComparison.Ordinal).Replace("\n", "%0A", StringComparison.Ordinal);
    }

    private static string Line(TargetReport report)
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

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
