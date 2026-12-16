using System.Diagnostics;

namespace Isotope.Tests;

public class BuildTests
{
    private static readonly string Child = Path.Combine(
        AppContext.BaseDirectory, "testchild", OperatingSystem.IsWindows() ? "Isotope.TestChild.exe" : "Isotope.TestChild");

    private static Target T(string name, params Target[] dependsOn) => new(name, _ => Task.FromResult<Step>(new Ok()), dependsOn);

    private static async Task<(int Code, string Output, string Error)> Run(string[] args, params Target[] targets) =>
        await Run(args, CancellationToken.None, targets);

    private static async Task<(int Code, string Output, string Error)> Run(string[] args, CancellationToken ct, params Target[] targets)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var code = await Build.Run(args, output, error, annotate: false, ct, targets);
        return (code, output.ToString(), error.ToString());
    }

    // What a run on GitHub Actions adds after the same run's usual output.
    private static async Task<string> Annotations(params Target[] targets)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        using var summary = new StringWriter { NewLine = "\n" };
        var args = targets.Select(target => target.Name).ToArray();
        var code = await Build.Run(args, output, error, annotate: true, CancellationToken.None, targets);
        var plain = await Build.Run(args, summary, error, annotate: false, CancellationToken.None, targets);
        await Assert.That(code).IsEqualTo(plain);
        await Assert.That(Shape(output.ToString())).StartsWith(Shape(summary.ToString()));
        var added = output.ToString().Split('\n').Skip(summary.ToString().Split('\n').Length - 1);
        return string.Join("\n", added).TrimEnd('\n');
    }

    private static Target Returns(string name, Step step) => new(name, _ => Task.FromResult(step));

    // Durations vary: keep each line up to its duration.
    private static string Shape(string output) =>
        string.Join("\n", output.TrimEnd('\n').Split('\n').Select(line => line.Split(" (")[0]));

    // The README example, with each Sh.Run replaced by an in-process action that records its arguments.
    private static async Task<(int Code, string Output, string Error, string Ran)> Readme(string[] args, Step compileResult)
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
    [Arguments("DeployServer")]
    [Arguments("deployserver")]
    [Arguments("DEPLOY-SERVER")]
    public async Task Run_target_named_as_in_CSharp_runs_the_kebab_target(string name)
    {
        var (code, output, error) = await Run([name], T("deploy-server"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("OK     deploy-server");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_exact_name_wins_over_a_name_without_dashes()
    {
        var (code, output, _) = await Run(["ab"], T("a-b"), T("ab"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("OK     ab");
    }

    [Test]
    public async Task Run_name_matching_several_targets_without_dashes_returns_2()
    {
        var (code, output, error) = await Run(["AB"], T("a-b"), T("ab-"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output).IsEqualTo("");
        await Assert.That(error).IsEqualTo("error: 'AB' names several targets: a-b, ab- (write one in full)\n");
    }

    [Test]
    public async Task Run_skip_does_not_run_the_target_nor_its_own_dependencies_and_returns_0()
    {
        var ran = new List<string>();
        Target Counted(string name, params Target[] dependsOn) => new(name, _ => { lock (ran) { ran.Add(name); } return new Ok(); }, dependsOn);
        var restore = Counted("restore");
        var compile = Counted("compile", restore);
        var docker = Counted("docker-build", compile);
        var version = Counted("version");
        var deploy = Counted("deploy-server", docker, version);

        var (code, output, error) = await Run(["DeployServer", "--skip", "DockerBuild"], deploy);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("SKIP   docker-build: --skip\nOK     version\nOK     deploy-server");
        await Assert.That(string.Join(",", ran.Order(StringComparer.Ordinal))).IsEqualTo("deploy-server,version");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_skip_keeps_a_dependency_another_target_still_needs()
    {
        var restore = T("restore");
        var clean = T("clean");
        var ci = T("ci", clean, T("compile", restore));

        var (code, output, _) = await Run(["ci", "--skip", "clean"], ci);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("SKIP   clean: --skip\nOK     restore\nOK     compile\nOK     ci");
    }

    [Test]
    public async Task Run_skip_takes_several_names_separated_by_commas()
    {
        var (code, output, _) = await Run(["c", "--skip", "a, B"], T("c", T("a"), T("b")));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("SKIP   a: --skip\nSKIP   b: --skip\nOK     c");
    }

    [Test]
    public async Task Run_skip_of_an_unknown_target_returns_2_and_runs_nothing()
    {
        var (code, output, error) = await Run(["a", "--skip", "nope"], T("a"));

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(output).IsEqualTo("");
        await Assert.That(error).IsEqualTo("error: unknown target 'nope' in --skip (run with no arguments to list them)\n");
    }

    [Test]
    public async Task Run_skip_of_a_requested_target_skips_it()
    {
        var (code, output, _) = await Run(["a", "b", "--skip", "a"], T("a"), T("b"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(Shape(output)).IsEqualTo("SKIP   a: --skip\nOK     b");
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
    public async Task Run_help_lists_targets_and_returns_0()
    {
        var (code, output, error) = await Run(["--help"], T("test"));

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output).IsEqualTo("Targets:\n  test\n");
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
            if (p.Require("version", out var version) is { } missing)
            {
                return missing;
            }

            await Task.Yield();
            return new CheckFailed($"stamped {version}");
        });

        var (code, output, error) = await Run(args, stamp);

        await Assert.That(code).IsEqualTo(1);
        await Assert.That(output).IsEqualTo("FAIL   stamp: missing parameter 'version'\n");
        await Assert.That(error).IsEqualTo("");
    }

    [Test]
    public async Task Run_on_GitHub_Actions_annotates_each_kind_of_failure_after_the_summary()
    {
        await Assert.That(await Annotations(Returns("test", new ToolFailed("dotnet", 1, "last line"))))
            .IsEqualTo("::error title=test::FAIL   test: dotnet exited with code 1");
        await Assert.That(await Annotations(Returns("test", new ToolTimedOut("dotnet", TimeSpan.FromSeconds(90)))))
            .IsEqualTo("::error title=test::FAIL   test: dotnet timed out after 90 s");
        await Assert.That(await Annotations(Returns("pack", new ToolNotFound("nuget"))))
            .IsEqualTo("::error title=pack::FAIL   pack: nuget not found");
        await Assert.That(await Annotations(Returns("push", new MissingParameter("api-key"))))
            .IsEqualTo("::error title=push::FAIL   push: missing parameter 'api-key'");
        await Assert.That(await Annotations(Returns("coverage", new CheckFailed("below 95"))))
            .IsEqualTo("::error title=coverage::FAIL   coverage: below 95");
        await Assert.That(await Annotations(new Target("test", _ => throw new InvalidOperationException("boom"))))
            .IsEqualTo("::error title=test::CRASH  test: InvalidOperationException: boom");
    }

    // GitHub shows 10 errors per step: a skipped target would take the place of a cause.
    [Test]
    public async Task Run_on_GitHub_Actions_annotates_no_target_that_succeeded_or_was_skipped()
    {
        var failing = Returns("compile", new CheckFailed("no"));

        await Assert.That(await Annotations(T("restore"))).IsEqualTo("");
        await Assert.That(await Annotations(failing, T("test", failing), T("lint")))
            .IsEqualTo("::error title=compile::FAIL   compile: no");
    }

    [Test]
    public async Task Run_on_GitHub_Actions_annotates_every_failure_in_report_order() =>
        await Assert.That(await Annotations(Returns("b", new CheckFailed("1")), Returns("a", new CheckFailed("2"))))
            .IsEqualTo("::error title=b::FAIL   b: 1\n::error title=a::FAIL   a: 2");

    [Test]
    public async Task Run_on_GitHub_Actions_escapes_the_title_and_the_message() =>
        await Assert.That(await Printed(annotate: true, Returns("a:b,c%", new ToolNotFound("x,y:z 100%\r\n::warning::injected"))))
            .IsEqualTo("FAIL   a:b,c%: x,y:z 100%\n| ::warning::injected not found\n::error title=a%3Ab%2Cc%25::FAIL   a:b,c%25: x,y:z 100%25%0D%0A::warning::injected not found\n");

    // Its own token expired, say: the run was not cancelled, so this target is the cause.
    [Test]
    public async Task Run_on_GitHub_Actions_annotates_a_target_that_cancelled_itself() =>
        await Assert.That(await Annotations(Returns("test", new Cancelled()))).IsEqualTo("::error title=test::CANCEL test");

    [Test]
    public async Task Run_on_GitHub_Actions_annotates_no_target_of_a_cancelled_run()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        await Build.Run(["test"], output, error, annotate: true, cts.Token, T("test"));

        await Assert.That(output.ToString()).IsEqualTo("CANCEL test\n");
    }

    // A tool that is itself a build: GitHub read its line live, and ignores the indent of the tail.
    [Test]
    public async Task Run_on_GitHub_Actions_does_not_repeat_the_annotation_of_a_nested_build()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        var tool = Returns("test", new ToolFailed("dotnet", 1, "FAIL   inner: no\n::error title=inner::FAIL   inner: no\n  ::error title=x::y"));

        await Build.Run(["test"], output, error, annotate: true, CancellationToken.None, tool);

        await Assert.That(output.ToString()).IsEqualTo(
            "FAIL   test: dotnet exited with code 1\n    FAIL   inner: no\n    | ::error title=inner::FAIL   inner: no\n    |   ::error title=x::y\n"
            + "::error title=test::FAIL   test: dotnet exited with code 1\n");
    }

    private static async Task<string> Printed(bool annotate, Target target)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        await Build.Run([target.Name], output, error, annotate, CancellationToken.None, target);
        return output.ToString();
    }

    // What the runner obeys: `::` after white space, `##[name]` anywhere in a line. A name it does not know
    // may be the token of `::stop-commands::`, so every name counts.
    [Test]
    [Arguments("::warning::hello", "| ::warning::hello")]
    [Arguments("::error::hello", "| ::error::hello")]
    [Arguments("  \t::notice file=a.cs::hello", "|   \t::notice file=a.cs::hello")]
    [Arguments("::group::hello", "| ::group::hello")]
    [Arguments("::stop-commands::token", "| ::stop-commands::token")]
    [Arguments("::token::", "| ::token::")]
    [Arguments("a\r\n::warning::b\r::endgroup::", "a\n    | ::warning::b\n    | ::endgroup::")]
    [Arguments("##[warning]hello", "##[\\warning]hello")]
    [Arguments("text ##[group]a ##[error]b", "text ##[\\group]a ##[\\error]b")]
    [Arguments("::warning::a ##[error]b", "| ::warning::a ##[\\error]b")]
    [Arguments("##[error]a ##[add-mask]b", "##[\\error]a ##[\\add-mask]b")]
    [Arguments("::add-mask-1::", "| ::add-mask-1::")]
    [Arguments("::add-mask ##[warning]a", "| ::add-mask ##[\\warning]a")]
    [Arguments("##[add-masked]a", "##[\\add-masked]a")]
    [Arguments("text ::warning::hello", "text ::warning::hello")]
    [Arguments("# [warning] std::vector", "# [warning] std::vector")]
    public async Task Run_on_GitHub_Actions_shows_the_orders_of_a_tool_as_text(string printed, string expected) =>
        await Assert.That(await Printed(annotate: true, Returns("test", new ToolFailed("dotnet", 1, printed))))
            .IsEqualTo($"FAIL   test: dotnet exited with code 1\n    {expected}\n::error title=test::FAIL   test: dotnet exited with code 1\n");

    // GitHub must obey these: without them it would print the secret elsewhere in the summary.
    [Test]
    [Arguments("::add-mask::secret", "::add-mask::secret")]
    [Arguments(" ::ADD-MASK x=y::secret", " ::ADD-MASK x=y::secret")]
    [Arguments("##[add-mask]secret", "##[add-mask]secret")]
    [Arguments("text ##[Add-Mask x=y]secret", "text ##[Add-Mask x=y]secret")]
    [Arguments("::unknown::text ##[add-mask]secret", "| ::unknown::text ##[add-mask]secret")]
    public async Task Run_on_GitHub_Actions_keeps_the_masks_of_a_tool(string printed, string expected) =>
        await Assert.That(await Printed(annotate: true, Returns("test", new ToolFailed("dotnet", 1, printed))))
            .IsEqualTo($"FAIL   test: dotnet exited with code 1\n    {expected}\n::error title=test::FAIL   test: dotnet exited with code 1\n");

    [Test]
    public async Task Run_on_GitHub_Actions_gives_no_order_in_a_status_line()
    {
        await Assert.That(await Printed(annotate: true, Returns("test", new ToolNotFound("x\r\n::warning::y"))))
            .IsEqualTo("FAIL   test: x\n| ::warning::y not found\n::error title=test::FAIL   test: x%0D%0A::warning::y not found\n");
        await Assert.That(await Printed(annotate: true, Returns("test", new MissingParameter("x\n::warning::y"))))
            .IsEqualTo("FAIL   test: missing parameter 'x\n| ::warning::y'\n::error title=test::FAIL   test: missing parameter 'x%0A::warning::y'\n");
        await Assert.That(await Printed(annotate: true, Returns("test", new CheckFailed("a ##[warning]b"))))
            .IsEqualTo("FAIL   test: a ##[\\warning]b\n::error title=test::FAIL   test: a ##[warning]b\n");
        await Assert.That(await Printed(annotate: true, Returns("a\n::group::b", new Cancelled())))
            .IsEqualTo("CANCEL a\n| ::group::b\n::error title=a%0A%3A%3Agroup%3A%3Ab::CANCEL a%0A::group::b\n");
    }

    [Test]
    public async Task Run_elsewhere_leaves_the_orders_of_a_tool_unchanged() =>
        await Assert.That(await Printed(annotate: false, Returns("test", new ToolFailed("x\r\n::warning::y", 1, " ::warning::a\r\n##[error]b"))))
            .IsEqualTo("FAIL   test: x\r\n::warning::y exited with code 1\n     ::warning::a\n    ##[error]b\n");

    // The commands a tool printed are not copied into an annotation.
    [Test]
    public async Task Run_on_GitHub_Actions_leaves_the_output_tail_out_of_the_annotation() =>
        await Assert.That(await Printed(annotate: true, Returns("test", new ToolFailed("dotnet", 1, "::error::from the tool"))))
            .IsEqualTo("FAIL   test: dotnet exited with code 1\n    | ::error::from the tool\n::error title=test::FAIL   test: dotnet exited with code 1\n");

    // A real process: the environment is read by the public entry point, which a build class also uses.
    [Test]
    [Arguments("true", "FAIL   fails: no\n::error title=fails::FAIL   fails: no")]
    [Arguments("false", "FAIL   fails: no")]
    [Arguments("", "FAIL   fails: no")]
    [Arguments(null, "FAIL   fails: no")]
    public async Task Run_of_a_build_class_annotates_only_when_GITHUB_ACTIONS_is_true(string? variable, string expected)
    {
        var start = new ProcessStartInfo(Child, ["build", "fails"]) { RedirectStandardOutput = true };
        start.Environment.Remove("GITHUB_ACTIONS");
        if (variable is not null)
        {
            start.Environment["GITHUB_ACTIONS"] = variable;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var child = Process.Start(start)!;
        try
        {
            var output = await child.StandardOutput.ReadToEndAsync(timeout.Token);
            await child.WaitForExitAsync(timeout.Token);

            await Assert.That(output.ReplaceLineEndings("\n").TrimEnd('\n')).IsEqualTo(expected);
            await Assert.That(child.ExitCode).IsEqualTo(1);
        }
        finally
        {
            child.Kill(); // does nothing once it exited
        }
    }
}
