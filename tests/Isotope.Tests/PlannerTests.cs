namespace Isotope.Tests;

public class PlannerTests
{
    private static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    // "a,b / c": levels separated by " / ", targets inside a level by ",". Plain strings keep assertions AOT-safe.
    private static string Shape(PlanResult result) => result.Value switch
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

    [Test]
    public async Task Plan_RunsAfter_target_in_the_plan_comes_first()
    {
        var clean = T("clean");
        var restore = T("restore") with { RunsAfter = [clean] };

        await Assert.That(Shape(Planner.Plan([restore, clean]))).IsEqualTo("clean / restore");
    }

    [Test]
    public async Task Plan_RunsAfter_target_not_requested_is_not_planned()
    {
        var restore = T("restore") with { RunsAfter = [T("clean")] };

        await Assert.That(Shape(Planner.Plan([restore]))).IsEqualTo("restore");
    }

    [Test]
    public async Task Plan_RunsAfter_reached_through_another_dependency_orders_the_chain()
    {
        var clean = T("clean");
        var restore = T("restore") with { RunsAfter = [clean] };
        var ci = T("ci", clean, T("test", T("compile", restore)));

        await Assert.That(Shape(Planner.Plan([ci]))).IsEqualTo("clean / restore / compile / test / ci");
    }

    [Test]
    public async Task Plan_array_given_to_RunsAfter_and_changed_after_does_not_change_the_plan()
    {
        var clean = T("clean");
        var waits = new[] { clean };
        var restore = T("restore") with { RunsAfter = waits };
        waits[0] = restore;

        await Assert.That(Shape(Planner.Plan([clean, restore]))).IsEqualTo("clean / restore");
    }

    [Test]
    public async Task Target_RunsAfter_is_empty_by_default_and_refuses_null()
    {
        await Assert.That(T("a").RunsAfter.Count).IsEqualTo(0);
        await Assert.That(() => T("a") with { RunsAfter = null! }).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Plan_two_targets_with_same_name_gives_DuplicateTargetName()
    {
        var result = Planner.Plan([T("x"), T("x")]);

        await Assert.That(result.Value).IsEqualTo(new DuplicateTargetName("x"));
    }

    [Test]
    public async Task Plan_array_changed_after_construction_does_not_change_the_plan()
    {
        var dependencies = new[] { T("restore") };
        var compile = T("compile", dependencies);
        dependencies[0] = compile;  // would have been a self-loop when the array was stored as is

        await Assert.That(Shape(Planner.Plan([compile]))).IsEqualTo("restore / compile");
    }

    [Test]
    public async Task Plan_array_given_to_with_and_changed_after_does_not_change_the_plan()
    {
        var dependencies = new[] { T("restore") };
        var compile = T("compile") with { DependsOn = dependencies };
        dependencies[0] = compile;

        await Assert.That(Shape(Planner.Plan([compile]))).IsEqualTo("restore / compile");
    }

    [Test]
    public async Task Target_null_dependencies_throw_ArgumentNullException()
    {
        await Assert.That(() => T("a", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => T("a") with { DependsOn = null! }).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Plan_no_targets_gives_empty_plan()
        => await Assert.That(Shape(Planner.Plan([]))).IsEqualTo("");

    [Test]
    public async Task Plan_names_differing_only_in_case_give_DuplicateTargetName()
        => await Assert.That(Planner.Plan([T("Build"), T("build")]).Value is DuplicateTargetName).IsTrue();
}
