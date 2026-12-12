using System.Globalization;

namespace Isotope.Tests;

public class ReporterTests
{
    private static TargetReport Report(string name, TargetOutcome outcome) =>
        new(new Target(name, _ => Task.FromResult<Step>(new Ok())), outcome);

    private static (int Code, string Output) Write(params TargetReport[] reports)
    {
        using var output = new StringWriter { NewLine = "\n" };
        var code = Reporter.Write(reports, output);
        return (code, output.ToString());
    }

    public static IEnumerable<Func<(TargetOutcome, string)>> FailingOutcomes()
    {
        yield return () => (new Skipped("dependency 'compile' did not succeed"), "SKIP   test: dependency 'compile' did not succeed");
        yield return () => (new Cancelled(), "CANCEL test");
        yield return () => (new Crashed(new InvalidOperationException("boom")), "CRASH  test: InvalidOperationException: boom");
        yield return () => (new ToolFailed("dotnet", 3, "error CS0001"), "FAIL   test: dotnet exited with code 3\n    error CS0001");
        yield return () => (new ToolTimedOut("dotnet", TimeSpan.FromSeconds(90)), "FAIL   test: dotnet timed out after 90 s");
        yield return () => (new ToolNotFound("dotnet"), "FAIL   test: dotnet not found");
        yield return () => (new MissingParameter("api-key"), "FAIL   test: missing parameter 'api-key'");
        yield return () => (new CheckFailed("Coverage 92.85% is below the 95% threshold"), "FAIL   test: Coverage 92.85% is below the 95% threshold");
        yield return () => (new CheckFailed("2 files differ:\r\nREADME.md\nbuild.cs"), "FAIL   test: 2 files differ: README.md build.cs");
        yield return () => (new CheckFailed(null!), "FAIL   test: "); // a null reason still reports, never throws
    }

    [Test]
    public async Task Write_all_Succeeded_prints_OK_lines_and_returns_0()
    {
        var (code, output) = Write(
            Report("restore", new Succeeded(TimeSpan.FromMilliseconds(260))),
            Report("compile", new Succeeded(TimeSpan.FromSeconds(12.34))));

        await Assert.That(output).IsEqualTo("OK     restore (0.3 s)\nOK     compile (12.3 s)\n");
        await Assert.That(code).IsEqualTo(0);
    }

    [Test]
    [MethodDataSource(nameof(FailingOutcomes))]
    public async Task Write_any_other_outcome_prints_its_line_and_returns_1(TargetOutcome outcome, string line)
    {
        var (code, output) = Write(Report("restore", new Succeeded(TimeSpan.Zero)), Report("test", outcome));

        await Assert.That(output).IsEqualTo($"OK     restore (0.0 s)\n{line}\n");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Write_failure_before_success_returns_1()
    {
        var (code, _) = Write(Report("lint", new ToolFailed("dotnet", 1, "")), Report("test", new Succeeded(TimeSpan.Zero)));

        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Write_comma_decimal_culture_still_prints_a_dot()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
        try
        {
            var (_, output) = Write(Report("test", new Succeeded(TimeSpan.FromSeconds(1.5))));

            await Assert.That(output).IsEqualTo("OK     test (1.5 s)\n");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public async Task Write_ToolFailed_prints_its_output_tail_indented_under_the_FAIL_line()
    {
        var (_, output) = Write(
            Report("test", new ToolFailed("dotnet", 2, "Failed Sum_adds\nTest run summary: Failed!")),
            Report("pack", new Succeeded(TimeSpan.Zero)));

        await Assert.That(output).IsEqualTo(
            "FAIL   test: dotnet exited with code 2\n    Failed Sum_adds\n    Test run summary: Failed!\nOK     pack (0.0 s)\n");
    }

    [Test]
    public async Task Write_ToolFailed_with_an_empty_tail_prints_only_the_FAIL_line()
    {
        var (_, output) = Write(Report("test", new ToolFailed("dotnet", 2, "")));

        await Assert.That(output).IsEqualTo("FAIL   test: dotnet exited with code 2\n");
    }

    [Test]
    public async Task Write_ToolFailed_with_a_blank_tail_prints_only_the_FAIL_line()
    {
        var (_, output) = Write(Report("test", new ToolFailed("dotnet", 2, "\n  ")));

        await Assert.That(output).IsEqualTo("FAIL   test: dotnet exited with code 2\n");
    }

    [Test]
    public async Task Write_ToolFailed_blank_tail_line_prints_an_empty_line()
    {
        var (_, output) = Write(Report("test", new ToolFailed("dotnet", 2, "a\n\nb")));

        await Assert.That(output).IsEqualTo("FAIL   test: dotnet exited with code 2\n    a\n\n    b\n");
    }

    [Test]
    public async Task Write_ToolFailed_CRLF_tail_prints_one_indented_line_each()
    {
        var (_, output) = Write(Report("test", new ToolFailed("dotnet", 2, "a\r\nb")));

        await Assert.That(output).IsEqualTo("FAIL   test: dotnet exited with code 2\n    a\n    b\n");
    }

    [Test]
    public async Task Write_multi_line_crash_message_stays_on_one_line()
    {
        var (_, output) = Write(Report("test", new Crashed(new InvalidOperationException("a\nb"))));

        await Assert.That(output).IsEqualTo("CRASH  test: InvalidOperationException: a b\n");
    }

    [Test]
    public async Task Write_default_outcome_prints_CRASH_and_returns_1()
    {
        var (code, output) = Write(Report("test", default));

        await Assert.That(output).IsEqualTo("CRASH  test: no outcome\n");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Annotate_default_outcome_is_an_error()
    {
        using var output = new StringWriter { NewLine = "\n" };
        Reporter.Annotate([Report("test", default)], output, runCancelled: false);

        await Assert.That(output.ToString()).IsEqualTo("::error title=test::CRASH  test: no outcome\n");
    }

    [Test]
    public async Task Write_no_reports_prints_nothing_and_returns_0()
    {
        var (code, output) = Write();

        await Assert.That(output).IsEqualTo("");
        await Assert.That(code).IsEqualTo(0);
    }

    // Only Build.Run on GitHub Actions changes them: an MCP client also reads this text.
    [Test]
    public async Task Write_leaves_the_orders_of_a_tool_unchanged() =>
        await Assert.That(Write(Report("test", new ToolFailed("dotnet", 1, "::warning::a\n##[error]b"))).Output)
            .IsEqualTo("FAIL   test: dotnet exited with code 1\n    ::warning::a\n    ##[error]b\n");
}
