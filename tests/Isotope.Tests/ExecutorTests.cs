namespace Isotope.Tests;

public class ExecutorTests
{
    static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    static async Task<string> RunShape(params Target[] requested) => Shape(await RunReports(requested));

    [Test]
    public async Task Run_all_actions_ok_gives_only_Succeeded_in_plan_order()
    {
        var restore = T("restore");
        var compile = T("compile", restore);
        var test = T("test", compile);

        var shape = await RunShape(test, T("lint"));

        await Assert.That(shape).IsEqualTo("restore:Succeeded, lint:Succeeded, compile:Succeeded, test:Succeeded");
    }

    static async Task<IReadOnlyList<TargetReport>> RunReports(params Target[] requested)
    {
        if (Planner.Plan(requested).Value is not ExecutionPlan plan)
            throw new InvalidOperationException("test graph did not plan");
        return await Executor.Run(plan);
    }

    static string Shape(IEnumerable<TargetReport> reports) =>
        string.Join(", ", reports.Select(r => $"{r.Target.Name}:{r.Outcome.Value?.GetType().Name}"));

    static TargetOutcome OutcomeOf(IReadOnlyList<TargetReport> reports, string name) => reports.Single(r => r.Target.Name == name).Outcome;

    [Test]
    public async Task Run_dependency_fails_dependent_Skipped_and_independent_Succeeded()
    {
        var compile = new Target("compile", _ => Task.FromResult<Step>(new ToolFailed("dotnet", 3, "error CS0001")));

        var reports = await RunReports(T("test", compile), T("lint"));

        await Assert.That(Shape(reports)).IsEqualTo("compile:ToolFailed, lint:Succeeded, test:Skipped");
        await Assert.That((OutcomeOf(reports, "compile").Value as ToolFailed)?.ExitCode).IsEqualTo(3);
        await Assert.That((OutcomeOf(reports, "test").Value as Skipped)?.Reason).IsEqualTo("dependency 'compile' did not succeed");
    }

    [Test]
    public async Task Run_dependency_Skipped_dependent_Skipped_naming_its_direct_dependency()
    {
        var compile = new Target("compile", _ => Task.FromResult<Step>(new ToolFailed("dotnet", 1, "")));

        var reports = await RunReports(T("pack", T("test", compile)));

        await Assert.That(Shape(reports)).IsEqualTo("compile:ToolFailed, test:Skipped, pack:Skipped");
        await Assert.That((OutcomeOf(reports, "pack").Value as Skipped)?.Reason).IsEqualTo("dependency 'test' did not succeed");
    }

    [Test]
    public async Task Run_action_throws_synchronously_gives_Crashed_with_same_exception()
    {
        var error = new InvalidOperationException("boom");

        var reports = await RunReports(new Target("boom", _ => throw error));

        await Assert.That((OutcomeOf(reports, "boom").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }

    [Test]
    public async Task Run_action_returns_faulted_task_gives_Crashed_with_same_exception()
    {
        var error = new InvalidOperationException("boom");

        var reports = await RunReports(new Target("boom", _ => Task.FromException<Step>(error)));

        await Assert.That((OutcomeOf(reports, "boom").Value as Crashed)?.Error).IsSameReferenceAs(error);
    }
}
