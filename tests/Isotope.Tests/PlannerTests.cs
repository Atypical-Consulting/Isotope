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

    [Test]
    public async Task Plan_chain_orders_dependencies_first()
    {
        var restore = T("restore");
        var compile = T("compile", restore);
        var test = T("test", compile);

        await Assert.That(Shape(Planner.Plan([test]))).IsEqualTo("restore / compile / test");
    }

    [Test]
    public async Task Plan_independent_targets_share_a_level()
        => await Assert.That(Shape(Planner.Plan([T("lint"), T("docs")]))).IsEqualTo("lint,docs");

    [Test]
    public async Task Plan_diamond_plans_shared_dependency_once()
    {
        var a = T("a");
        var d = T("d", T("b", a), T("c", a));

        await Assert.That(Shape(Planner.Plan([d]))).IsEqualTo("a / b,c / d");
    }

    [Test]
    public async Task Plan_target_requested_twice_appears_once()
    {
        var restore = T("restore");

        await Assert.That(Shape(Planner.Plan([T("compile", restore), restore]))).IsEqualTo("restore / compile");
    }
}
