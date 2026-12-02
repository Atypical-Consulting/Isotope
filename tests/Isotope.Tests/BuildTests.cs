namespace Isotope.Tests;

public class BuildTests
{
    static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    static async Task<(int Code, string Output, string Error)> Run(string[] args, params Target[] targets) =>
        await Run(args, CancellationToken.None, targets);

    static async Task<(int Code, string Output, string Error)> Run(string[] args, CancellationToken ct, params Target[] targets)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var code = await Build.Run(args, output, error, ct, targets);
        return (code, output.ToString(), error.ToString());
    }

    // Durations vary: keep each line up to its duration.
    static string Shape(string output) =>
        string.Join("\n", output.TrimEnd('\n').Split('\n').Select(line => line.Split(" (")[0]));

    // The README example, with each Sh.Run replaced by an in-process action that records its arguments.
    static async Task<(int Code, string Output, string Error, string Ran)> Readme(string[] args, Step compileResult)
    {
        var ran = new List<string>();
        Task<Step> Sh(Step result, params string[] command)
        {
            ran.Add(string.Join(" ", command));
            return Task.FromResult(result);
        }

        var p = new Params(args);
        var config = p.Get("configuration", "Release");

        Target restore = new("restore", ct => Sh(new Ok(), "dotnet", "restore"));
        Target compile = new("compile", ct => Sh(compileResult, "dotnet", "build", "-c", config, "--no-restore"), restore);
        Target test = new("test", ct => Sh(new Ok(), "dotnet", "test", "--no-build", "-c", config), compile);

        var (code, output, error) = await Run(args, restore, compile, test);
        return (code, output, error, string.Join("; ", ran));
    }

    [Test]
    public async Task Run_readme_example_all_succeed_returns_0()
    {
        var (code, output, error, ran) = await Readme(["test", "--configuration", "Debug"], new Ok());

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("OK     restore\nOK     compile\nOK     test");
        await Assert.That(error).IsEqualTo("");
        await Assert.That(ran).IsEqualTo("dotnet restore; dotnet build -c Debug --no-restore; dotnet test --no-build -c Debug");
    }

    [Test]
    public async Task Run_readme_example_failing_action_returns_1()
    {
        var (code, output, error, _) = await Readme(["test"], new ToolFailed("dotnet", 1, ""));

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(Shape(output)).IsEqualTo(
            "OK     restore\nFAIL   compile: dotnet exited with code 1\nSKIP   test: dependency 'compile' did not succeed");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_unknown_target_returns_2_and_names_it_on_error()
    {
        var (code, output, error) = await Run(["test", "deploy"], T("test"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).IsEqualTo("error: unknown target 'deploy' (run with no arguments to list them)\n");
        await Assert.That(output).IsEqualTo("");
    }

    [Test]
    public async Task Run_no_target_lists_targets_with_dependencies_and_returns_0()
    {
        var restore = T("restore");
        var lint = T("lint");
        var compile = T("compile", restore);

        var (code, output, error) = await Run([], T("test", compile, lint), lint);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output).IsEqualTo("Targets:\n  restore\n  lint\n  compile (depends on: restore)\n  test (depends on: compile, lint)\n");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_options_without_target_returns_2_error_on_error_and_lists_targets_on_output()
    {
        // `--verbose test` reads `test` as the flag's value: no target is named.
        var (code, output, error) = await Run(["--verbose", "test"], T("test"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).IsEqualTo("error: no target named (put target names before options, or after --)\n");
        await Assert.That(output).IsEqualTo("Targets:\n  test\n");
    }

    [Test]
    public async Task Run_target_after_bare_double_dash_runs()
    {
        var (code, output, error) = await Run(["--verbose", "--", "test"], T("test"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("OK     test");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_dependency_not_passed_is_still_runnable_by_name()
    {
        var (code, output, _) = await Run(["RESTORE"], T("compile", T("restore")));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("OK     restore");
    }

    [Test]
    public async Task Run_duplicate_target_name_returns_2_on_error()
    {
        var (code, output, error) = await Run(["test"], T("test"), T("test"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).IsEqualTo("error: two targets are named 'test'\n");
        await Assert.That(output).IsEqualTo("");
    }

    [Test]
    public async Task Run_cancelled_before_start_reports_CANCEL_and_returns_1()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var (code, output, _) = await Run(["test"], cts.Token, T("test"));

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output).IsEqualTo("CANCEL test\n");
    }

    [Test]
    public async Task Run_only_unknown_target_returns_2_error_only_on_error()
    {
        var (code, output, error) = await Run(["deploy"], T("test"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).IsEqualTo("error: unknown target 'deploy' (run with no arguments to list them)\n");
        await Assert.That(output).IsEqualTo("");
    }

    [Test]
    public async Task Run_bare_double_dash_without_target_returns_2_and_lists_targets()
    {
        var (code, output, error) = await Run(["--"], T("test"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(error).IsEqualTo("error: no target named (put target names before options, or after --)\n");
        await Assert.That(output).IsEqualTo("Targets:\n  test\n");
    }

    [Test]
    public async Task Run_target_returning_a_missing_required_option_is_reported_and_returns_1()
    {
        string[] args = ["stamp", "--version"];
        var p = new Params(args, _ => null);
        Target stamp = new("stamp", async _ =>
        {
            if (p.Require("version", out var version) is { } missing) return missing;
            await Task.Yield();
            return new CheckFailed($"stamped {version}");
        });

        var (code, output, error) = await Run(args, stamp);

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output).IsEqualTo("FAIL   stamp: missing parameter 'version'\n");
        await Assert.That(error).IsEqualTo("");
    }
}
