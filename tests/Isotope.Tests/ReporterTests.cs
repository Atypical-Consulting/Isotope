namespace Isotope.Tests;

public class ReporterTests
{
    static TargetReport Report(string name, TargetOutcome outcome) =>
        new(new Target(name, _ => Task.FromResult<Step>(new Ok())), outcome);

    static (int Code, string Output) Write(params TargetReport[] reports)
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
        yield return () => (new ToolFailed("dotnet", 3, "error CS0001"), "FAIL   test: dotnet exited with code 3");
        yield return () => (new ToolTimedOut("dotnet", TimeSpan.FromSeconds(90)), "FAIL   test: dotnet timed out after 90 s");
        yield return () => (new ToolNotFound("dotnet"), "FAIL   test: dotnet not found");
        yield return () => (new MissingParameter("api-key"), "FAIL   test: missing parameter 'api-key'");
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
    public async Task Write_no_reports_prints_nothing_and_returns_0()
    {
        var (code, output) = Write();

        await Assert.That(output).IsEqualTo("");
        await Assert.That(code).IsEqualTo(0);
    }
}
