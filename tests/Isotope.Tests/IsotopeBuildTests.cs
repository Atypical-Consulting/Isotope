#pragma warning disable CA1822 // a target is an instance method by default, as a user writes it

using Isotope.Tests.Other;

namespace Isotope.Tests;

internal static class Child
{
    private static readonly string Path = System.IO.Path.Combine(
        AppContext.BaseDirectory, "testchild", OperatingSystem.IsWindows() ? "Isotope.TestChild.exe" : "Isotope.TestChild");

    public static Cmd Cmd(params string[] args) => new(Path, args);
}

internal sealed partial class NamesBuild(string[] args) : IsotopeBuild(args)
{
    // Declared before its dependencies: the generated list is dependencies first.
    [Target, After(nameof(Compile), nameof(Restore))]
    private Step CheckCoverage() => new Ok();

    [Target, After(nameof(Restore))]
    internal Cmd Compile() => Child.Cmd("exit", "0");

    [Target]
    public Cmd Restore() => Child.Cmd("exit", "0");

    [Target]
    private Step TestAOT() => new Ok();

    [Target]
    private Step HTTPServer() => new Ok();

    [Target]
    private Step Net11Build() => new Ok();

    [Target]
    private Step Pack_Core() => new Ok();

    public Step NotATarget() => new Ok();
}

internal sealed partial class WaitsBuild(string[] args) : IsotopeBuild(args)
{
    [Target, After(nameof(Compile)), RunsAfter(nameof(Clean))]
    private Step Test() => new Ok();

    [Target, RunsAfter(nameof(Clean), nameof(Restore))]
    private Step Compile() => new Ok();

    [Target]
    private Step Restore() => new Ok();

    [Target]
    private Step Clean() => new Ok();
}

internal sealed partial class CmdsBuild(string[] args, string path) : IsotopeBuild(args)
{
    [Target]
    private Cmd[] Several() => [Child.Cmd("exit", "0"), Child.Cmd("exit", "3"), Child.Cmd("touch", path)];

    [Target]
    private Cmd[] Nothing() => [];

    [Target]
    private Cmd One() => Child.Cmd("touch", path);
}

internal sealed partial class StepsBuild(string[] args) : IsotopeBuild(args)
{
    public List<string> Ran { get; } = [];
    public CancellationToken Received { get; private set; }

    [Target]
    private Step Fails()
    {
        Ran.Add("fails");
        return new CheckFailed("Coverage 79% is below 80%");
    }

    [Target]
    private Step Throws()
    {
        Ran.Add("throws");
        throw new InvalidOperationException("boom");
    }

    [Target]
    private Cmd ThrowsBeforeTheCommand()
    {
        Ran.Add("throws-before");
        throw new InvalidOperationException("no command");
    }

    [Target]
    private async Task<Step> Waits(CancellationToken ct)
    {
        Received = ct;
        await Task.Yield();
        return new Ok();
    }

    [Target]
    private Step WaitsSynchronously(CancellationToken ct)
    {
        Received = ct;
        return new Ok();
    }

    [Target]
    private Cmd CommandWithToken(CancellationToken ct)
    {
        Received = ct;
        return Child.Cmd("exit", "0");
    }

    [Target]
    private Task<Step> WithoutToken() => Task.FromResult<Step>(new Ok());

    [Target]
    private async Task Awaits(CancellationToken ct)
    {
        Received = ct;
        await Task.Yield();
        Ran.Add("awaits");
    }

    [Target]
    private void Returns() => Ran.Add("returns");

    [Target]
    private async Task FailsDeep()
    {
        await Task.Yield();
        Helper();
    }

    [Target]
    private static void ThrowsFromVoid() => throw new InvalidOperationException("void boom");

    private static void Helper() => throw new StepFailedException(new ToolFailed("kubectl", 1, "forbidden"));
}

internal sealed partial class OptionsBuild(string[] args) : IsotopeBuild(args)
{
    public string Configuration => Option("Release");
    public string ApiKey => Option("none");
    public string Named => Option("fallback", "OtherName");
    public string ReadFromEnvironment => Option("unset");
    public string Pushed { get; private set; } = "";

    [Target]
    private async Task<Step> Push(CancellationToken ct)
    {
        if (Require("api-key", out var key) is { } missing)
        {
            return missing;
        }

        Pushed = key;
        return await Sh.Run(Child.Cmd("exit", "0"), ct);
    }
}

internal sealed partial class UnprefixedBuild(string[] args) : IsotopeBuild(args)
{
    protected override string EnvironmentPrefix => "";

    // Names no other test reads: the variables set for them cannot change another test's result.
    public string IsotopeGitHubProbe => Option("unset");
    public bool IsotopeFlagProbe => Flag();
    public bool Verbose => Flag();

    [Target]
    private static Step Nothing() => new Ok();
}

internal sealed partial class @class(string[] args) : IsotopeBuild(args)
{
    [Target]
    private static Step Static() => new CheckFailed("the static method ran");

    [Target]
    private Step @new() => new Ok();

    // Names the generated code uses itself: they must still mean the methods.
    [Target, After(nameof(@new))]
    private Step ct(CancellationToken token) => token.CanBeCanceled ? new Ok() : new CheckFailed("not the run's token");

    [Target, After(nameof(ct))]
    private Step t0() => new Ok();

    [Target, After(nameof(t0))]
    private Step Task() => new Ok();
}

public class IsotopeBuildTests
{
    private static async Task<(int Code, string Output)> Run(IsotopeBuild build, CancellationToken ct = default)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var code = await Build.Run([.. build.Args], output, error, annotate: false, ct, [.. build.Targets]);
        // Durations vary: keep each line up to its duration.
        return (code, error.ToString() + string.Join("\n", output.ToString().TrimEnd('\n').Split('\n').Select(line => line.Split(" (")[0])));
    }

    private static string Names(IsotopeBuild build) => string.Join(" ", build.Targets.Select(t => t.Name));

    private static string DependsOn(IsotopeBuild build, string name) =>
        string.Join(" ", build.Targets.Single(t => t.Name == name).DependsOn.Select(t => t.Name));

    [Test]
    public async Task Method_name_becomes_kebab_case()
    {
        await Assert.That(Names(new NamesBuild([]))).IsEqualTo("restore compile check-coverage test-aot http-server net11-build pack_core");
    }

    [Test]
    public async Task After_becomes_dependency()
    {
        var build = new NamesBuild([]);

        await Assert.That(DependsOn(build, "check-coverage")).IsEqualTo("compile restore");
        await Assert.That(DependsOn(build, "compile")).IsEqualTo("restore");
        await Assert.That(DependsOn(build, "restore")).IsEqualTo("");
    }

    [Test]
    public async Task RunsAfter_becomes_RunsAfter_and_a_dependency_stays_one()
    {
        var targets = new WaitsBuild([]).Targets;
        string Waits(string name) => string.Join(" ", targets.Single(t => t.Name == name).RunsAfter.Select(t => t.Name));

        await Assert.That(Waits("test")).IsEqualTo("clean");
        await Assert.That(Waits("compile")).IsEqualTo("clean restore");
        await Assert.That(string.Join(" ", targets.Single(t => t.Name == "test").DependsOn.Select(t => t.Name))).IsEqualTo("compile");
        // Every target comes after the ones it waits for, as Target needs them built first.
        await Assert.That(string.Join(" ", targets.Select(t => t.Name))).IsEqualTo("restore clean compile test");
    }

    [Test]
    public async Task Targets_is_the_same_list_each_time()
    {
        var build = new NamesBuild([]);

        await Assert.That(ReferenceEquals(build.Targets, build.Targets)).IsTrue();
    }

    [Test]
    public async Task Run_named_target_runs_its_dependencies()
    {
        var (code, output) = await Run(new NamesBuild(["check-coverage"]));

        await Assert.That(output).IsEqualTo("OK     restore\nOK     compile\nOK     check-coverage");
        await Assert.That(code).IsEqualTo(0);
    }

    [Test]
    public async Task Public_run_returns_the_exit_code()
    {
        await Assert.That(await new StepsBuild(["without-token"]).Run()).IsEqualTo(0);
        await Assert.That(await new StepsBuild(["fails"]).Run()).IsEqualTo(1);
        await Assert.That(await new StepsBuild(["no-such-target"]).Run()).IsEqualTo(2);
    }

    private static async Task<T> WithPath<T>(Func<string, Task<T>> test)
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"touch-{Guid.NewGuid():N}");
        try
        {
            return await test(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Cmd_is_really_run()
    {
        var (code, created) = await WithPath(async path => ((await Run(new CmdsBuild(["one"], path))).Code, File.Exists(path)));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(created).IsTrue();
    }

    [Test]
    public async Task Cmd_array_stops_at_first_failure()
    {
        var (output, created) = await WithPath(async path => ((await Run(new CmdsBuild(["several"], path))).Output, File.Exists(path)));

        await Assert.That(output).Matches("^FAIL   several: .*Isotope.TestChild(.exe)? exited with code 3$");
        await Assert.That(created).IsFalse();
    }

    [Test]
    public async Task Empty_cmd_array_is_a_failed_check()
    {
        var (code, output) = await Run(new CmdsBuild(["nothing"], ""));

        await Assert.That(output).IsEqualTo("FAIL   nothing: no command to run");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Sync_step_failure_is_reported()
    {
        var (code, output) = await Run(new StepsBuild(["fails"]));

        await Assert.That(output).IsEqualTo("FAIL   fails: Coverage 79% is below 80%");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Sync_step_exception_is_crashed()
    {
        var reports = await Crashes("throws");

        await Assert.That(reports).IsEqualTo("boom");
    }

    [Test]
    [Arguments("awaits")]
    [Arguments("returns")]
    public async Task Task_and_void_targets_succeed_when_they_return(string name)
    {
        var build = new StepsBuild([name]);

        var (code, output) = await Run(build);

        await Assert.That(output).IsEqualTo($"OK     {name}");
        await Assert.That(code).IsEqualTo(0);
        await Assert.That(string.Join(" ", build.Ran)).IsEqualTo(name);
    }

    [Test]
    public async Task Step_thrown_deep_in_a_task_target_is_reported_as_that_step()
    {
        var (code, output) = await Run(new StepsBuild(["fails-deep"]));

        await Assert.That(output).StartsWith("FAIL   fails-deep: kubectl exited with code 1");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Void_target_exception_is_crashed()
    {
        var reports = await Crashes("throws-from-void");

        await Assert.That(reports).IsEqualTo("void boom");
    }

    [Test]
    public async Task Cmd_method_exception_is_crashed()
    {
        var reports = await Crashes("throws-before-the-command");

        await Assert.That(reports).IsEqualTo("no command");
    }

    [Test]
    [Arguments("one")]
    [Arguments("several")]
    public async Task Cmd_target_passes_the_token_to_its_command(string name)
    {
        // Target.Run directly: Build.Run would not start the target once its token is cancelled.
        var target = new CmdsBuild([], "").Targets.Single(t => t.Name == name);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var step = await target.Run(cts.Token);

        await Assert.That(step.Value is Cancelled).IsTrue();
    }

    private static async Task<string> Crashes(string name)
    {
        var target = new StepsBuild([]).Targets.Single(t => t.Name == name);
        var plan = (ExecutionPlan)Planner.Plan([target]).Value!;
        var report = (await Executor.Run(plan)).Single();
        return report.Outcome.Value is Crashed crashed ? crashed.Error.Message : $"unexpected {report.Outcome.Value}";
    }

    [Test]
    public async Task Targets_read_runs_no_work()
    {
        var build = new StepsBuild([]);

        await Assert.That(build.Targets.Count).IsEqualTo(11);
        await Assert.That(build.Ran).IsEmpty();
    }

    [Test]
    [Arguments("waits")]
    [Arguments("waits-synchronously")]
    [Arguments("command-with-token")]
    [Arguments("awaits")]
    public async Task Task_step_receives_the_run_token(string name)
    {
        using var cts = new CancellationTokenSource();
        var build = new StepsBuild([name]);

        await Run(build, cts.Token);

        await Assert.That(build.Received).IsEqualTo(cts.Token);
    }

    [Test]
    public async Task Option_property_reads_its_kebab_name()
    {
        var build = new OptionsBuild(["push", "--configuration", "Debug", "--api-key", "secret", "--other-name", "given"]);

        await Assert.That(build.Configuration).IsEqualTo("Debug");
        await Assert.That(build.ApiKey).IsEqualTo("secret");
        await Assert.That(build.Named).IsEqualTo("given");
    }

    [Test]
    public async Task Option_missing_is_the_fallback()
    {
        var build = new OptionsBuild(["push"]);

        await Assert.That(build.Configuration).IsEqualTo("Release");
        await Assert.That(build.ApiKey).IsEqualTo("none");
        await Assert.That(build.Named).IsEqualTo("fallback");
    }

    [Test]
    public async Task Option_property_falls_back_to_the_environment()
    {
        // This name is read by this test only: the variable cannot change another test's result.
        Environment.SetEnvironmentVariable("ISOTOPE_READ_FROM_ENVIRONMENT", "from the environment");
        try
        {
            await Assert.That(new OptionsBuild([]).ReadFromEnvironment).IsEqualTo("from the environment");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ISOTOPE_READ_FROM_ENVIRONMENT", null);
        }
    }

    [Test]
    public async Task Option_reads_an_unprefixed_variable_ignoring_case_and_underscores()
    {
        Environment.SetEnvironmentVariable("Isotope_GITHUB_probe", "token");
        try
        {
            await Assert.That(new UnprefixedBuild([]).IsotopeGitHubProbe).IsEqualTo("token");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Isotope_GITHUB_probe", null);
        }
    }

    [Test]
    [Arguments(new string[0], false)]
    [Arguments(new[] { "--verbose" }, true)]
    [Arguments(new[] { "--verbose", "true" }, true)]
    [Arguments(new[] { "--verbose=TRUE" }, true)]
    [Arguments(new[] { "--verbose", "false" }, false)]
    [Arguments(new[] { "--verbose=False" }, false)]
    public async Task Flag_is_on_unless_missing_or_false(string[] args, bool expected)
    {
        await Assert.That(new UnprefixedBuild(args).Verbose).IsEqualTo(expected);
    }

    [Test]
    public async Task Flag_reads_the_environment()
    {
        Environment.SetEnvironmentVariable("ISOTOPE_FLAG_PROBE", "1");
        try
        {
            await Assert.That(new UnprefixedBuild([]).IsotopeFlagProbe).IsTrue();
            await Assert.That(new UnprefixedBuild(["--isotope-flag-probe", "false"]).IsotopeFlagProbe).IsFalse();
        }
        finally
        {
            Environment.SetEnvironmentVariable("ISOTOPE_FLAG_PROBE", null);
        }
    }

    [Test]
    public async Task Require_missing_reports_the_parameter()
    {
        var (code, output) = await Run(new OptionsBuild(["push"]));

        await Assert.That(output).IsEqualTo("FAIL   push: missing parameter 'api-key'");
        await Assert.That(code).IsEqualTo(1);
    }

    [Test]
    public async Task Require_present_gives_the_value()
    {
        var build = new OptionsBuild(["push", "--api-key", "secret"]);

        var (code, _) = await Run(build);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(build.Pushed).IsEqualTo("secret");
    }

    [Test]
    public async Task Null_arguments_throw()
    {
        await Assert.That(() => new NamesBuild(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Static_target_runs()
    {
        var (_, output) = await Run(new @class(["static"]));

        await Assert.That(output).IsEqualTo("FAIL   static: the static method ran");
    }

    [Test]
    public async Task Keyword_method_name_compiles()
    {
        await Assert.That(Names(new @class([]))).IsEqualTo("static new ct t0 task");
    }

    [Test]
    public async Task Names_the_generated_code_uses_still_mean_the_methods()
    {
        using var cts = new CancellationTokenSource();

        var (_, output) = await Run(new @class(["task"]), cts.Token);

        await Assert.That(output).IsEqualTo("OK     new\nOK     ct\nOK     t0\nOK     task");
    }

    [Test]
    public async Task Namespaced_class_compiles()
    {
        await Assert.That(Names(new OtherBuild([]))).IsEqualTo("elsewhere");
    }

    [Test]
    public async Task Two_build_classes_keep_their_own_targets()
    {
        await Assert.That(Names(new GlobalBuild([]))).IsEqualTo("one two");
        await Assert.That(Names(new Other.GlobalBuild([]))).IsEqualTo("three");
        // Only the case differs: the generated files still get two names.
        await Assert.That(Names(new Other.Globalbuild([]))).IsEqualTo("four");
    }

    [Test]
    [Arguments("plain")]
    [Arguments("expression")]
    [Arguments("collection")]
    [Arguments("array")]
    [Arguments("named")]
    [Arguments("repeated")]
    public async Task After_names_are_kept_however_they_are_written(string target)
    {
        var dependencies = new AfterBuild([]).Targets.Single(t => t.Name == target).DependsOn;

        await Assert.That(string.Join(' ', dependencies.Select(t => t.Name))).IsEqualTo("a b");
    }
}
