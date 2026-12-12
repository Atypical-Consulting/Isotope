using Isotope.Mcp;

namespace Isotope.Tests;

// One test per TargetOutcome case, through the mapper isotope_run builds its result with.
public class McpOutcomeTests
{
    private static string Entry(TargetOutcome outcome) =>
        IsotopeMcp.Entry(new TargetReport(new Target("x", _ => Task.FromResult<Step>(new Ok())), outcome)).ToJsonString();

    [Test]
    public async Task Entry_Succeeded_gives_its_duration_in_milliseconds() =>
        await Assert.That(Entry(new Succeeded(TimeSpan.FromMilliseconds(1500.7))))
            .IsEqualTo("""{"name":"x","outcome":"succeeded","durationMs":1500}""");

    [Test]
    public async Task Entry_Skipped_gives_its_reason() =>
        await Assert.That(Entry(new Skipped("dependency failed")))
            .IsEqualTo("""{"name":"x","outcome":"skipped","reason":"dependency failed"}""");

    [Test]
    public async Task Entry_Cancelled_gives_only_the_outcome() =>
        await Assert.That(Entry(new Cancelled())).IsEqualTo("""{"name":"x","outcome":"cancelled"}""");

    [Test]
    public async Task Entry_Crashed_gives_the_exception_type_and_message_without_stack_trace()
    {
        Exception thrown;
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException e)
        {
            thrown = e;
        }

        await Assert.That(Entry(new Crashed(thrown)))
            .IsEqualTo("""{"name":"x","outcome":"crashed","exception":{"type":"InvalidOperationException","message":"boom"}}""");
    }

    [Test]
    public async Task Entry_ToolFailed_gives_the_tool_exit_code_and_output_tail_lines() =>
        await Assert.That(Entry(new ToolFailed("dotnet", 1, "first  \r\nsecond")))
            .IsEqualTo("""{"name":"x","outcome":"toolFailed","tool":"dotnet","exitCode":1,"outputTail":["first","second"]}""");

    [Test]
    public async Task Entry_ToolFailed_with_a_blank_tail_gives_no_lines() =>
        await Assert.That(Entry(new ToolFailed("dotnet", 2, " ")))
            .IsEqualTo("""{"name":"x","outcome":"toolFailed","tool":"dotnet","exitCode":2,"outputTail":[]}""");

    [Test]
    public async Task Entry_ToolTimedOut_gives_the_tool_and_the_timeout_in_milliseconds() =>
        await Assert.That(Entry(new ToolTimedOut("dotnet", TimeSpan.FromMinutes(2))))
            .IsEqualTo("""{"name":"x","outcome":"toolTimedOut","tool":"dotnet","afterMs":120000}""");

    [Test]
    public async Task Entry_ToolNotFound_gives_the_tool() =>
        await Assert.That(Entry(new ToolNotFound("dotnet")))
            .IsEqualTo("""{"name":"x","outcome":"toolNotFound","tool":"dotnet"}""");

    // `name` is the target's: the missing parameter's name goes under `parameter`.
    [Test]
    public async Task Entry_MissingParameter_gives_the_parameter_name() =>
        await Assert.That(Entry(new MissingParameter("api-key")))
            .IsEqualTo("""{"name":"x","outcome":"missingParameter","parameter":"api-key"}""");

    [Test]
    public async Task Entry_CheckFailed_gives_the_reason() =>
        await Assert.That(Entry(new CheckFailed("Coverage 92.85% is below the 95% threshold")))
            .IsEqualTo("""{"name":"x","outcome":"checkFailed","reason":"Coverage 92.85% is below the 95% threshold"}""");
}
