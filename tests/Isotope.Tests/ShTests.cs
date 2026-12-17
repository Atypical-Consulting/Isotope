using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using TUnit.Core.Enums;

namespace Isotope.Tests;

public class ShTests
{
    private static readonly string Child = Path.Combine(
        AppContext.BaseDirectory, "testchild", OperatingSystem.IsWindows() ? "Isotope.TestChild.exe" : "Isotope.TestChild");

    private static string Describe(Step step) => step.Value switch
    {
        Ok => "ok",
        ToolFailed failed => $"failed {failed.ExitCode}",
        ToolTimedOut timedOut => $"timed out after {timedOut.After.TotalMilliseconds} ms",
        ToolNotFound notFound => $"not found {notFound.Tool}",
        Cancelled => "cancelled",
        var other => $"unexpected {other}",
    };

    [Test]
    public async Task Run_echo_writes_the_command_before_its_output()
    {
        using var output = new StringWriter { NewLine = "\n" };

        await Sh.Run(Child, ["echo-args", "one", "two words", ""], output: output, echo: true);

        await Assert.That(output.ToString()).IsEqualTo($"> {Child} echo-args one \"two words\" \"\"\n[one]\n[two words]\n[]\n");
    }

    [Test]
    public async Task Run_to_the_console_echoes_by_default()
    {
        var (step, lines) = await Sh.Capture(Child, ["run-lines", "x"]);

        await Assert.That(Describe(step)).IsEqualTo("ok");
        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[0]).Matches("^> .*Isotope.TestChild(.exe)? lines x$");
        await Assert.That(lines[1]).IsEqualTo("x");
    }

    [Test]
    public async Task Run_to_a_writer_does_not_echo_by_default()
    {
        using var output = new StringWriter { NewLine = "\n" };

        await Sh.Run(Child, ["echo-args", "one"], output: output);

        await Assert.That(output.ToString()).IsEqualTo("[one]\n");
    }

    [Test]
    public async Task Capture_returns_stdout_lines_and_the_step()
    {
        using var errors = new StringWriter();

        var (step, lines) = await Sh.Capture(Child, ["both", "to-out", "to-err", "5"], errorOutput: errors);

        await Assert.That(Describe(step)).IsEqualTo("failed 5");
        await Assert.That(string.Join("|", lines)).IsEqualTo("to-out");
        await Assert.That(errors.ToString().Trim()).IsEqualTo("to-err");
    }

    [Test]
    public async Task Capture_drops_blank_lines()
    {
        var (step, lines) = await Sh.Capture(Child, ["lines", "a", "", " ", "b c"]);

        await Assert.That(Describe(step)).IsEqualTo("ok");
        await Assert.That(string.Join("|", lines)).IsEqualTo("a|b c");
    }

    [Test]
    public async Task Run_exit_zero_returns_Ok()
    {
        var step = await Sh.Run(Child, ["exit", "0"], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    public async Task Run_non_zero_exit_returns_ToolFailed_with_the_code()
    {
        var step = await Sh.Run(Child, ["exit", "3"], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("failed 3");
    }

    [Test]
    public async Task Run_writes_each_output_line_to_the_writer()
    {
        using var output = new StringWriter();

        await Sh.Run(Child, ["echo-args", "one", "two"], output: output);

        await Assert.That(output.ToString().ReplaceLineEndings("\n")).IsEqualTo("[one]\n[two]\n");
    }

    [Test]
    public async Task Run_stderr_lines_reach_the_writer_and_the_tail()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        // An unknown mode makes the child write "unknown mode bogus" to stderr and exit 64.
        var step = await Sh.Run(Child, ["bogus"], output: output);

        await Assert.That(Describe(step)).IsEqualTo("failed 64");
        await Assert.That(output.ToString().Trim()).IsEqualTo("unknown mode bogus");
        await Assert.That(step.Value is ToolFailed f ? f.OutputTail : "").IsEqualTo("unknown mode bogus");
    }

    [Test]
    public async Task Run_environment_sets_a_variable_for_the_tool_only()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var name = $"ISOTOPE_TEST_{Guid.NewGuid():N}";

        var step = await Sh.Run(Child, ["env", name], environment: new Dictionary<string, string?> { [name] = "a b=c" }, output: output);

        await Assert.That(Describe(step)).IsEqualTo("ok");
        await Assert.That(output.ToString().Trim()).IsEqualTo("a b=c");
        await Assert.That(Environment.GetEnvironmentVariable(name)).IsNull();
    }

    [Test]
    public async Task Run_environment_null_value_removes_an_inherited_variable()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        // PATH is set in every environment the tests run in.
        await Sh.Run(Child, ["env", "PATH"], environment: new Dictionary<string, string?> { ["PATH"] = null }, output: output);

        await Assert.That(output.ToString().Trim()).IsEqualTo("<unset>");
    }

    [Test]
    public async Task Run_without_environment_the_tool_inherits_the_build_environment()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        // Not PATH: a host may append to it for its child (seen on a Windows runner).
        string variable = OperatingSystem.IsWindows() ? "USERPROFILE" : "HOME";

        await Sh.Run(Child, ["env", variable], output: output);

        await Assert.That(output.ToString().Trim()).IsEqualTo(Environment.GetEnvironmentVariable(variable));
    }

    [Test]
    public async Task Run_errorOutput_receives_stderr_and_output_keeps_stdout_alone()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var errors = new StringWriter(CultureInfo.InvariantCulture);

        var step = await Sh.Run(Child, ["both", "to-out", "to-err", "5"], output: output, errorOutput: errors);

        await Assert.That(Describe(step)).IsEqualTo("failed 5");
        await Assert.That(output.ToString().Trim()).IsEqualTo("to-out");
        await Assert.That(errors.ToString().Trim()).IsEqualTo("to-err");
        // The tail still holds both streams: it explains the failure.
        await Assert.That(step.Value is ToolFailed f ? string.Join(",", f.OutputTail.Split('\n').Order(StringComparer.Ordinal)) : "").IsEqualTo("to-err,to-out");
    }

    [Test]
    public async Task Run_starts_the_tool_in_the_working_directory()
    {
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"cwd-{Guid.NewGuid():N}")).FullName;
        try
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);

            await Sh.Run(Child, ["cwd"], workingDirectory: directory, output: output);

            await Assert.That(output.ToString().Trim()).IsEqualTo(directory);
        }
        finally
        {
            Directory.Delete(directory);
        }
    }

    [Test]
    public async Task Run_passes_spaces_quotes_backslashes_and_empty_arguments_verbatim()
    {
        using var output = new StringWriter();
        string[] args = ["a b", "say \"hi\"", @"C:\dir\", "", @"\\server\share", @"ends\\", "\"", "tab\there"];

        await Sh.Run(Child, ["echo-args", .. args], output: output);

        var expected = string.Concat(args.Select(arg => $"[{arg}]\n"));
        await Assert.That(output.ToString().ReplaceLineEndings("\n")).IsEqualTo(expected);
    }

    [Test]
    public async Task Run_missing_executable_returns_ToolNotFound()
    {
        var step = await Sh.Run("isotope-no-such-tool", [], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("not found isotope-no-such-tool");
    }

    [Test]
    public async Task Run_tool_path_without_its_extension_returns_Ok()
    {
        // On Windows the file is Isotope.TestChild.exe: found through PATHEXT.
        var tool = Path.Combine(AppContext.BaseDirectory, "testchild", "Isotope.TestChild");

        var step = await Sh.Run(tool, ["exit", "0"], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    [RunOn(OS.Windows)]
    public async Task Run_bare_name_of_a_com_tool_on_the_path_returns_Ok()
    {
        // chcp.com in System32: CreateProcess alone only tries chcp.exe.
        var step = await Sh.Run("chcp", [], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    public async Task Run_closes_stdin_so_a_reading_tool_sees_eof()
    {
        using var output = new StringWriter();

        var step = await Sh.Run(Child, ["read-stdin"], timeout: TimeSpan.FromSeconds(30), output: output);

        await Assert.That(Describe(step)).IsEqualTo("ok");
        await Assert.That(output.ToString().Trim()).IsEqualTo("eof");
    }

    [Test]
    public async Task Run_timeout_elapsed_returns_ToolTimedOut()
    {
        var step = await Sh.Run(Child, ["sleep", "10000"], timeout: TimeSpan.FromMilliseconds(100), output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("timed out after 100 ms");
    }

    [Test]
    public async Task Run_timeout_kills_the_whole_process_tree()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        // Long enough for the child to start its grandchild and print the PID, even on a cold CI runner.
        var step = await Sh.Run(Child, ["spawn-and-sleep"], timeout: TimeSpan.FromSeconds(3), output: output);

        await Assert.That(Describe(step)).IsEqualTo("timed out after 3000 ms");
        await Assert.That(output.ToString()).Contains("grandchild ");
        await Assert.That(await IsAliveAfterGrace(GrandchildPid(output.ToString()))).IsFalse();
    }

    [Test]
    public async Task Run_cancelled_token_returns_Cancelled_and_kills_the_whole_process_tree()
    {
        using var cts = new CancellationTokenSource();
        using var output = new WatchingWriter(line =>
        {
            if (line.StartsWith("grandchild ", StringComparison.Ordinal))
            {
                // Off the reader thread: Sh.Run holds the writer lock while calling us.
                _ = cts.CancelAsync();
            }
        });

        var step = await Sh.Run(Child, ["spawn-and-sleep"], timeout: TimeSpan.FromSeconds(30), output: output, ct: cts.Token);

        await Assert.That(Describe(step)).IsEqualTo("cancelled");
        await Assert.That(await IsAliveAfterGrace(GrandchildPid(output.ToString()))).IsFalse();
    }

    [Test]
    public async Task Run_tool_exits_while_a_grandchild_holds_the_output_returns_Ok_with_its_lines()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        try
        {
            // The tool exits at once; only the grandchild holds the output open. The fix returns about
            // 2 s after the exit. The 30 s timeout only bounds a regression, which would still report
            // Ok (the tool exited before it fired), so the elapsed time is what catches it.
            var started = Stopwatch.GetTimestamp();
            var step = await Sh.Run(Child, ["spawn-and-exit"], timeout: TimeSpan.FromSeconds(30), output: output);
            var elapsed = Stopwatch.GetElapsedTime(started);

            await Assert.That(Describe(step)).IsEqualTo("ok");
            await Assert.That(elapsed).IsLessThan(TimeSpan.FromSeconds(10));
            await Assert.That(output.ToString()).Contains("grandchild ");
        }
        finally
        {
            KillIfRunning(output.ToString());
        }
    }

    [Test]
    public async Task Run_large_output_on_both_streams_completes_without_deadlock()
    {
        var step = await Sh.Run(Child, ["spam", "10000000"], timeout: TimeSpan.FromSeconds(30), output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    public async Task Run_failed_output_tail_holds_only_the_last_20_lines()
    {
        // 50 lines, then exit 3.
        var step = await Sh.Run(Child, ["spam", "5000", "3"], timeout: TimeSpan.FromSeconds(30), output: TextWriter.Null);

        var tailLines = step.Value is ToolFailed failed ? failed.OutputTail.Split('\n').Length : -1;
        await Assert.That(tailLines).IsEqualTo(20);
        // Each stream keeps its order and line 0 has 24 stdout lines after it, so it can never be in the tail.
        await Assert.That(step.Value is ToolFailed f && !f.OutputTail.Contains("00000000 ", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Run_tool_in_a_missing_folder_returns_ToolNotFound()
    {
        var tool = Path.Combine(AppContext.BaseDirectory, "no-such-folder", "tool");

        var step = await Sh.Run(tool, [], output: TextWriter.Null);

        await Assert.That(Describe(step)).IsEqualTo($"not found {tool}");
    }

    [Test]
    public async Task Run_missing_working_directory_throws_before_starting()
    {
        var missing = Path.Combine(AppContext.BaseDirectory, "no-such-folder");

        await Assert.That(() => Sh.Run(Child, ["exit", "0"], workingDirectory: missing, output: TextWriter.Null))
            .Throws<DirectoryNotFoundException>();
    }

    [Test]
    public async Task Run_already_cancelled_token_returns_Cancelled_without_starting()
    {
        // A missing tool would say ToolNotFound if Run tried to start it.
        var step = await Sh.Run("isotope-no-such-tool", [], output: TextWriter.Null, ct: new CancellationToken(canceled: true));

        await Assert.That(Describe(step)).IsEqualTo("cancelled");
    }

    [Test]
    public async Task Run_invalid_timeout_throws_before_starting()
    {
        // A missing tool would say ToolNotFound if Run tried to start it before arming the timeout.
        await Assert.That(() => Sh.Run("isotope-no-such-tool", [], timeout: TimeSpan.FromSeconds(-5), output: TextWriter.Null))
            .Throws<ArgumentOutOfRangeException>();
    }

    private static int GrandchildPid(string output) =>
        int.Parse(output.ReplaceLineEndings("\n").Split('\n').First(l => l.StartsWith("grandchild ", StringComparison.Ordinal))[11..], CultureInfo.InvariantCulture);

    private static void KillIfRunning(string output)
    {
        if (!output.Contains("grandchild ", StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            using var grandchild = Process.GetProcessById(GrandchildPid(output));

            // The PID may have been reused if the grandchild died early: only kill our own helper.
            if (grandchild.ProcessName == "Isotope.TestChild")
            {
                grandchild.Kill();
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Already gone, exited between the lookup and the kill, or not ours to kill.
        }
    }

    // A killed process can linger briefly until it is reaped; give it a few seconds.
    private static async Task<bool> IsAliveAfterGrace(int pid)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    return false;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }

            await Task.Delay(100);
        }

        return true;
    }

    private sealed class WatchingWriter(Action<string> onLine) : StringWriter(CultureInfo.InvariantCulture)
    {
        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            onLine(value ?? "");
        }
    }

    [Test]
    public async Task Run_cmd_passes_arguments_verbatim()
    {
        // The child names its mode on stderr and exits 64: the tail shows the argument as received.
        var step = await Sh.Run(new Cmd(Child, "two words \"quoted\" $HOME %PATH%", "ignored"));

        await Assert.That(step.Value is ToolFailed f ? f.OutputTail : Describe(step)).IsEqualTo("unknown mode two words \"quoted\" $HOME %PATH%");
    }

    [Test]
    public async Task Cmd_args_are_copied()
    {
        var args = new List<string> { "exit", "0" };
        var first = new Cmd(Child, args);
        var second = first with { Args = args };

        args[1] = "3";

        await Assert.That(first.Args[1]).IsEqualTo("0");
        await Assert.That(second.Args[1]).IsEqualTo("0");
    }

    [Test]
    public async Task Cmd_null_args_throw()
    {
        await Assert.That(() => new Cmd(Child, (IReadOnlyList<string>)null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Run_cmds_stops_at_first_failure()
    {
        var first = Path.Combine(AppContext.BaseDirectory, $"touch-{Guid.NewGuid():N}");
        var third = Path.Combine(AppContext.BaseDirectory, $"touch-{Guid.NewGuid():N}");
        try
        {
            var step = await Sh.Run([new Cmd(Child, "touch", first), new Cmd(Child, "exit", "3"), new Cmd(Child, "touch", third)]);

            await Assert.That(Describe(step)).IsEqualTo("failed 3");
            await Assert.That(File.Exists(first)).IsTrue();
            await Assert.That(File.Exists(third)).IsFalse();
        }
        finally
        {
            File.Delete(first);
            File.Delete(third);
        }
    }

    [Test]
    public async Task Run_cmds_all_succeed_returns_Ok()
    {
        var step = await Sh.Run([new Cmd(Child, "exit", "0"), new Cmd(Child, "exit", "0")]);

        await Assert.That(Describe(step)).IsEqualTo("ok");
    }

    [Test]
    public async Task Run_no_cmd_is_a_failed_check()
    {
        var step = await Sh.Run([]);

        await Assert.That(step.Value is CheckFailed check ? check.Reason : Describe(step)).IsEqualTo("no command to run");
    }

    [Test]
    public async Task Run_cmd_and_cmds_receive_the_token()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.That(Describe(await Sh.Run(new Cmd(Child, "exit", "0"), cts.Token))).IsEqualTo("cancelled");
        await Assert.That(Describe(await Sh.Run([new Cmd(Child, "exit", "0")], cts.Token))).IsEqualTo("cancelled");
        await Assert.That(Describe(await Sh.Run([], cts.Token))).IsEqualTo("cancelled");
    }
}
