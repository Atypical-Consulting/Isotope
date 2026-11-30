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

    [Test]
    public async Task Plan_two_targets_with_same_name_gives_DuplicateTargetName()
    {
        var result = Planner.Plan([T("x"), T("x")]);

        await Assert.That(result.Value).IsEqualTo(new DuplicateTargetName("x"));
    }

    [Test]
    public async Task Plan_cycle_gives_DependencyCycle_with_its_path()
    {
        var bDependencies = new Target[1];
        var b = T("b", bDependencies);
        var a = T("a", b);
        bDependencies[0] = a;  // records are immutable, but an array can still be mutated after construction

        var result = Planner.Plan([a]);

        await Assert.That(result.Value is DependencyCycle cycle ? string.Join(" > ", cycle.Path) : $"{result.Value}")
            .IsEqualTo("a > b > a");
    }

    [Test]
    public async Task Plan_self_dependency_gives_DependencyCycle()
    {
        var dependencies = new Target[1];
        var a = T("a", dependencies);
        dependencies[0] = a;

        await Assert.That(Planner.Plan([a]).Value is DependencyCycle).IsTrue();
    }

    [Test]
    public async Task Plan_no_targets_gives_empty_plan()
        => await Assert.That(Shape(Planner.Plan([]))).IsEqualTo("");

    [Test]
    public async Task Plan_cycle_path_excludes_finished_siblings()
    {
        // a -> [c, b], b -> a: c finishes before the loop is found and must not appear in the path.
        var aDependencies = new Target[2];
        var a = T("a", aDependencies);
        aDependencies[0] = T("c");
        aDependencies[1] = T("b", a);

        var result = Planner.Plan([a]);

        await Assert.That(result.Value is DependencyCycle cycle ? string.Join(" > ", cycle.Path) : $"{result.Value}")
            .IsEqualTo("a > b > a");
    }

    [Test]
    public async Task Plan_names_differing_only_in_case_give_DuplicateTargetName()
        => await Assert.That(Planner.Plan([T("Build"), T("build")]).Value is DuplicateTargetName).IsTrue();
}
