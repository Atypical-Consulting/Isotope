namespace Isotope.Tests;

public class PlannerTests
{
    static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    // "a,b / c": levels separated by " / ", targets inside a level by ",". Plain strings keep assertions AOT-safe.
    static string Shape(PlanResult result) => result.Value switch
    {
        ExecutionPlan plan => string.Join(" / ", plan.Levels.Select(level => string.Join(",", level.Select(t => t.Name)))),
        var other => $"not a plan: {other}",
    };

    [Test]
    public async Task Plan_single_target_gives_one_level_holding_it()
        => await Assert.That(Shape(Planner.Plan([T("build")]))).IsEqualTo("build");
}
