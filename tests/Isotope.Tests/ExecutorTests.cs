namespace Isotope.Tests;

public class ExecutorTests
{
    static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    static async Task<string> RunShape(params Target[] requested)
    {
        if (Planner.Plan(requested).Value is not ExecutionPlan plan)
            throw new InvalidOperationException("test graph did not plan");
        var reports = await Executor.Run(plan);
        return string.Join(", ", reports.Select(r => $"{r.Target.Name}:{r.Outcome.Value?.GetType().Name}"));
    }

    [Test]
    public async Task Run_all_actions_ok_gives_only_Succeeded_in_plan_order()
    {
        var restore = T("restore");
        var compile = T("compile", restore);
        var test = T("test", compile);

        var shape = await RunShape(test, T("lint"));

        await Assert.That(shape).IsEqualTo("restore:Succeeded, lint:Succeeded, compile:Succeeded, test:Succeeded");
    }
}
