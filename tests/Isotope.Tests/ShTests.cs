namespace Isotope.Tests;

public class ShTests
{
    static readonly string Child = Path.Combine(
        AppContext.BaseDirectory, "testchild", OperatingSystem.IsWindows() ? "Isotope.TestChild.exe" : "Isotope.TestChild");

    static string Describe(Step step) => step.Value switch
    {
        Ok => "ok",
        ToolFailed failed => $"failed {failed.ExitCode}",
        ToolTimedOut timedOut => $"timed out after {timedOut.After.TotalMilliseconds} ms",
        ToolNotFound notFound => $"not found {notFound.Tool}",
        Cancelled => "cancelled",
        var other => $"unexpected {other}",
    };

    [Test]
    public async Task Run_exit_zero_returns_Ok()
    {
        var step = await Sh.Run(Child, ["exit", "0"], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    public async Task Run_non_zero_exit_returns_ToolFailed_with_the_code()
    {
        var step = await Sh.Run(Child, ["exit", "3"], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("failed 3");
    }

    [Test]
    public async Task Run_writes_each_output_line_to_the_writer()
    {
        using var output = new StringWriter();

        await Sh.Run(Child, ["echo-args", "one", "two"], output: output);

        await Assert.That(output.ToString().ReplaceLineEndings("\n")).IsEqualTo("[one]\n[two]\n");
    }
}
