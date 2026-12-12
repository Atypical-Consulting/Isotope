using System.Globalization;
using TUnit.Core.Enums;

namespace Isotope.Tests;

/// <summary>.cmd and .bat tools (#43). cmd.exe runs them, so every test here starts the real one.</summary>
[RunOn(OS.Windows)]
public class ShScriptTests
{
    private static readonly string Child = Path.Combine(AppContext.BaseDirectory, "testchild", "Isotope.TestChild.exe");

    // Passes its arguments on the way npm.cmd does.
    private static readonly string EchoAll = $"@\"{Child}\" echo-args %*\r\n@exit /b 7\r\n";

    // Reads them one by one and unquoted: the script most likely to run a piece of one.
    private const string EchoEach = "@echo off\r\n:next\r\nif \"%~1\"==\"\" exit /b 7\r\necho [%~1]\r\nshift\r\ngoto next\r\n";

    private static string Describe(Step step) => step.Value switch
    {
        Ok => "ok",
        ToolFailed failed => $"failed {failed.ExitCode}",
        ToolNotFound => "not found",
        CheckFailed => "refused",
        var other => $"unexpected {other}",
    };

    private static string Lines(StringWriter output) => output.ToString().ReplaceLineEndings("\n");

    private static async Task InFolder(Func<string, Task> test, string name = "plain")
    {
        var root = Directory.CreateTempSubdirectory("isotope-script-");
        try
        {
            await test(root.CreateSubdirectory(name).FullName);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task<string> Script(string folder, string file, string text)
    {
        await File.WriteAllTextAsync(Path.Combine(folder, file), text);
        return Path.Combine(folder, Path.GetFileNameWithoutExtension(file));
    }

    // Runs with `folders` added after the real PATH. Only used by tests that share the PATH key.
    private static async Task WithPath(string folders, Func<Task> test)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", $"{path};{folders}");
        try
        {
            await test();
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
        }
    }

    [Test]
    [Arguments(".cmd")]
    [Arguments(".bat")]
    public Task Run_script_without_its_extension_passes_its_arguments_and_exit_code(string extension) => InFolder(async folder =>
    {
        var tool = await Script(folder, "script" + extension, EchoAll);
        using var output = new StringWriter();

        var step = await Sh.Run(tool, ["a b", "@scope/pkg@~1.2.3", "--prefix", @"C:\dir\sub", " x ", "a+b_c:d"], output: output);

        await Assert.That(Describe(step)).IsEqualTo("failed 7");
        await Assert.That(Lines(output)).IsEqualTo("[a b]\n[@scope/pkg@~1.2.3]\n[--prefix]\n[C:\\dir\\sub]\n[ x ]\n[a+b_c:d]\n");
    });

    // Every ASCII character and some lookalikes, at each end and in the middle: refused, or the script
    // gets it unchanged however it reads it. Nothing in between.
    [Test]
    public Task Run_script_by_bare_name_gets_every_character_unchanged_or_never_starts() => InFolder(async folder =>
    {
        var all = await Script(folder, "all.cmd", EchoAll);
        var each = await Script(folder, "each.cmd", EchoEach);
        var accepted = new List<string>();
        foreach (var c in Enumerable.Range(0, 256).Select(i => (char)i).Concat("\u02BA\u01C0\u01C3\u2028\u2029\uFF02\uFF06\uFF05"))
        {
            foreach (var arg in (string[])[$"a{c}b", $"{c}ab", $"ab{c}", $"{c}"])
            {
                using var output = new StringWriter();
                if (await Sh.Run(all, [arg], output: output) is ToolFailed)
                {
                    await Assert.That(Lines(output)).IsEqualTo($"[{arg}]\n");
                    accepted.Add(arg);
                }
                else
                {
                    await Assert.That(Lines(output)).IsEqualTo("");
                }
            }
        }

        // Only what stays a visible word for `if "%~1"==""` and `echo`.
        var words = accepted.Where(a => a.Trim().Length > 0).ToArray();
        using var echoed = new StringWriter();
        await Assert.That(Describe(await Sh.Run(each, words, output: echoed))).IsEqualTo("failed 7");
        await Assert.That(Lines(echoed)).IsEqualTo(string.Concat(words.Select(w => $"[{w}]\n")));
        await Assert.That(words).Contains("a@b");
        await Assert.That(words).Contains("a b");
        await Assert.That(words.Any(w => w.IndexOfAny([.. "\"&|<>^%!()=,;*?\r\n\0"]) >= 0)).IsFalse();
    });

    // Both scripts, the bare path and the full name: no payload may create the marker file.
    [Test]
    [Arguments("x&type nul>pwned")]
    [Arguments("x|type nul>pwned")]
    [Arguments("x\"&type nul>pwned&\"")]
    [Arguments("\"&type nul>pwned&rem ")]
    [Arguments("a b\"&type nul>pwned&\"c d")]
    [Arguments("a b\\\"&type nul>pwned&rem ")]
    [Arguments("%CMDCMDLINE:~-1%&type nul>pwned&rem ")]
    [Arguments("a b%CMDCMDLINE:~-1%&type nul>pwned&rem ")]
    [Arguments("^\"&type nul>pwned&rem ")]
    [Arguments("x\ntype nul>pwned")]
    [Arguments("x\r\ntype nul>pwned")]
    [Arguments("x\"\ntype nul>pwned\n\"")]
    [Arguments(">pwned")]
    [Arguments("a >pwned")]
    [Arguments("(type nul>pwned)")]
    [Arguments("%PATH%")]
    [Arguments("a %PATH%")]
    [Arguments("!PATH!")]
    [Arguments("<nul")]
    [Arguments("x\0y")]
    public Task Run_script_with_an_argument_cmd_could_run_or_expand_is_refused(string payload) => InFolder(async folder =>
    {
        var marker = Path.Combine(folder, "pwned");
        foreach (var text in (string[])[EchoAll, EchoEach])
        {
            var bare = await Script(folder, "script.cmd", text);
            foreach (var tool in (string[])[bare, bare + ".cmd", bare + ".CMD", bare + ".cmd.", bare + ".cmd .. ", bare + ".cmd\0.exe", $"\"{bare}.cmd\"", $"{bare}.cmd\" \"x"])
            {
                using var output = new StringWriter();
                var step = await Sh.Run(tool, ["first", payload], workingDirectory: folder, output: output);

                await Assert.That(File.Exists(marker)).IsFalse();
                await Assert.That(Describe(step)).IsEqualTo("refused");
                await Assert.That(Lines(output)).IsEqualTo("");
            }
        }
    });

    [Test]
    public Task Run_script_refuses_each_dangerous_character_on_its_own() => InFolder(async folder =>
    {
        var bare = await Script(folder, "script.cmd", EchoAll);
        await Script(folder, "other.bat", EchoAll);
        var other = Path.Combine(folder, "other");
        foreach (var c in "\"&|<>^%!()\u007f\u0080\u0085\u009f".Concat(Enumerable.Range(0, 32).Select(i => (char)i)))
        {
            foreach (var tool in (string[])[bare, bare + ".cmd", other, other + ".bat"])
            {
                foreach (var arg in (string[])[$"a{c}b", $"a {c}b", $"{c}"])
                {
                    var step = await Sh.Run(tool, ["first", arg], output: TextWriter.Null);
                    await Assert.That($"U+{(int)c:X4} {Describe(step)}").IsEqualTo($"U+{(int)c:X4} refused");
                }
            }
        }
    });

    [Test]
    public Task Run_script_name_cmd_could_misread_is_refused_without_any_argument() => InFolder(async folder =>
    {
        var script = await Script(folder, "script.cmd", EchoAll) + ".cmd";
        foreach (var tool in (string[])[$"\"{script}\"", $"{script}\" \"x", $"{script}\" & type nul>pwned & \"", script + "\0.exe", script + "\n", "\""])
        {
            await Assert.That(Describe(await Sh.Run(tool, [], workingDirectory: folder, output: TextWriter.Null))).IsEqualTo("refused");
        }
    });

    // However Windows would resolve the name, the arguments are checked.
    [Test]
    [Arguments(@"script.cmd\.")]
    [Arguments("script.cmd/.")]
    [Arguments(@"script.cmd\")]
    [Arguments(@"script.cmd\sub\..")]
    [Arguments(@"script.cmd\sub\..\")]
    [Arguments(@"sub\..\script.cmd\. ")]
    [Arguments(@"script.cmd::$DATA")]
    [Arguments(@"script.cmd:x")]
    public Task Run_script_under_another_spelling_is_refused_too(string name) => InFolder(async folder =>
    {
        await Script(folder, "script.cmd", EchoAll);
        var tool = Path.Combine(folder, name);
        foreach (var spelling in (string[])[tool, $"\"{tool}\""])
        {
            var step = await Sh.Run(spelling, ["x\"&type nul>pwned&\""], workingDirectory: folder, output: TextWriter.Null);

            await Assert.That(Describe(step)).IsEqualTo("refused");
            await Assert.That(File.Exists(Path.Combine(folder, "pwned"))).IsFalse();
        }
    });

    [Test]
    public Task Run_script_next_to_a_unix_script_of_the_same_name_starts() => InFolder(async folder =>
    {
        // As npm does in node_modules/.bin, and Gradle with gradlew and gradlew.bat.
        var tool = await Script(folder, "script.cmd", EchoAll);
        await File.WriteAllTextAsync(tool, "#!/bin/sh\necho unix\n");
        using var output = new StringWriter();

        await Assert.That(Describe(await Sh.Run(tool, ["a b"], output: output))).IsEqualTo("failed 7");
        await Assert.That(Lines(output)).IsEqualTo("[a b]\n");
        await Assert.That(Describe(await Sh.Run(tool, ["a&b"], output: TextWriter.Null))).IsEqualTo("refused");
    });

    [Test]
    public Task Run_script_in_a_network_folder_is_refused() => InFolder(async folder =>
    {
        // cmd.exe would run it in C:\Windows.
        var tool = await Script(folder, "script.cmd", EchoAll);

        await Assert.That(Describe(await Sh.Run(tool, [], workingDirectory: @"\\?\" + folder, output: TextWriter.Null))).IsEqualTo("refused");
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_full_name_found_on_the_path_is_checked_too() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        await Script(folder, name, EchoAll);

        await WithPath(folder, async () =>
        {
            await Assert.That(Describe(await Sh.Run(name, ["a=b"], output: TextWriter.Null))).IsEqualTo("failed 7");
            await Assert.That(Describe(await Sh.Run(name, ["a&b"], output: TextWriter.Null))).IsEqualTo("refused");
        });
    });

    [Test]
    [Arguments("")]
    [Arguments(@"C:\dir\")]
    [Arguments(@"a b\")]
    [Arguments("a=b")]
    [Arguments("a,b")]
    [Arguments("a;b")]
    [Arguments("*")]
    [Arguments("/?")]
    [Arguments("é")]
    public Task Run_script_by_bare_name_refuses_what_a_script_could_split_or_drop(string arg) => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll);

        await Assert.That(Describe(await Sh.Run(tool, [arg], output: TextWriter.Null))).IsEqualTo("refused");
    });

    [Test]
    public Task Run_script_named_in_full_still_takes_what_cmd_cannot_run_or_expand() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll) + ".cmd";
        string[] args = ["-Dkey=value", "a,b;c", "", @"C:\dir\", "*", "é", "it's", "[x]{y}$`#?"];
        using var output = new StringWriter();

        var step = await Sh.Run(tool, args, output: output);

        await Assert.That(Describe(step)).IsEqualTo("failed 7");
        await Assert.That(Lines(output)).IsEqualTo(string.Concat(args.Select(a => $"[{a}]\n")));
    });

    [Test]
    public Task Run_script_named_in_full_gets_every_other_ascii_character_unchanged() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll) + ".cmd";
        var args = Enumerable.Range(' ', '~' - ' ' + 1).Select(i => (char)i).Where(c => !"\"&|<>^%!()".Contains(c))
            .SelectMany(c => (string[])[$"a{c}b", $"{c}ab", $"ab{c}", $"{c}"])
            .ToArray();
        using var output = new StringWriter();

        var step = await Sh.Run(tool, args, output: output);

        await Assert.That(Describe(step)).IsEqualTo("failed 7");
        await Assert.That(Lines(output)).IsEqualTo(string.Concat(args.Select(a => $"[{a}]\n")));
    });

    [Test]
    public Task Run_refused_argument_is_named_by_position_and_never_printed() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll);

        var step = await Sh.Run(tool, ["ok", "s3cret&"], output: TextWriter.Null);

        // PATHEXT spells the extension .CMD.
        await Assert.That(step.Value is CheckFailed c ? c.Reason.Replace(".CMD", ".cmd", StringComparison.Ordinal) : Describe(step))
            .IsEqualTo($"'{tool}.cmd' was not started: cmd.exe could misread argument 2 (character U+0026)");
    });

    [Test]
    [Arguments("a b")]
    [Arguments("R&D (x86) = , ; ' é")]
    public Task Run_script_in_a_folder_cmd_reads_as_text_starts(string name) => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", "@echo off\r\necho [%1]\r\nexit /b 7\r\n");
        foreach (var file in (string[])[tool, tool + ".cmd"])
        {
            using var output = new StringWriter();
            await Assert.That(Describe(await Sh.Run(file, ["x"], output: output))).IsEqualTo("failed 7");
            await Assert.That(Lines(output)).IsEqualTo("[x]\n");
        }
    }, name);

    [Test]
    [Arguments("a%OS%b")]
    [Arguments("a^b")]
    [Arguments("a!b")]
    public Task Run_script_in_a_folder_cmd_could_expand_is_refused(string name) => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll);
        foreach (var file in (string[])[tool, tool + ".cmd"])
        {
            await Assert.That(Describe(await Sh.Run(file, [], output: TextWriter.Null))).IsEqualTo("refused");
        }
    }, name);

    [Test]
    public Task Run_script_starts_in_the_working_directory() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", $"@\"{Child}\" cwd\r\n");
        var elsewhere = Directory.CreateDirectory(Path.Combine(folder, "else where")).FullName;
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        await Assert.That(Describe(await Sh.Run(tool, [], workingDirectory: elsewhere, output: output))).IsEqualTo("ok");
        await Assert.That(Lines(output)).IsEqualTo($"{elsewhere}\n");
    });

    [Test]
    public Task Run_script_with_a_line_too_long_for_cmd_is_never_truncated() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", EchoAll);
        foreach (var length in (int[])[7000, 8000, 8050, 8100, 8150, 8185, 8191, 8192, 9000, 20000, 32000])
        {
            string[] args = ["--first", new('x', length), "--last"];
            using var output = new StringWriter();

            var step = await Sh.Run(tool, args, output: output);

            if (Describe(step) == "failed 7")
            {
                await Assert.That(Lines(output)).IsEqualTo(string.Concat(args.Select(a => $"[{a}]\n")));
            }
            else
            {
                await Assert.That(Lines(output)).DoesNotContain("[--first]");
            }
        }
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_bare_name_finds_a_script_on_the_path() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}";
        await Script(folder, name + ".cmd", EchoAll);
        using var output = new StringWriter();

        await WithPath(folder, async () =>
        {
            await Assert.That(Describe(await Sh.Run(name, ["a b"], output: output))).IsEqualTo("failed 7");
            await Assert.That(Describe(await Sh.Run(name, ["a&b"], output: output))).IsEqualTo("refused");
        });

        await Assert.That(Lines(output)).IsEqualTo("[a b]\n");
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_bare_name_prefers_a_com_or_exe_later_on_the_path_to_a_script() => InFolder(async folder =>
    {
        // What starts today keeps starting: chcp.com prints a line, the scripts exit 7.
        var name = $"isotope-{Guid.NewGuid():N}";
        var later = Directory.CreateDirectory(Path.Combine(folder, "later")).FullName;
        await Script(folder, name + ".cmd", EchoAll);
        File.Copy(Path.Combine(Environment.SystemDirectory, "chcp.com"), Path.Combine(later, name + ".com"));

        await WithPath($"{folder};{later}", async () =>
            await Assert.That(Describe(await Sh.Run(name, [], output: TextWriter.Null))).IsEqualTo("ok"));
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_bare_name_never_finds_a_script_planted_in_the_current_or_working_folder() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}";
        var planted = Path.Combine(Environment.CurrentDirectory, name + ".cmd");
        await File.WriteAllTextAsync(planted, "@exit /b 9\r\n");
        try
        {
            await Script(folder, name + ".cmd", "@exit /b 9\r\n");

            // A relative PATH entry is the current folder under another name; so is C:name.
            await WithPath($".;{Path.GetPathRoot(Environment.CurrentDirectory)![..2]}", async () =>
            {
                foreach (var tool in (string[])[name, planted[..2] + name])
                {
                    var step = await Sh.Run(tool, [], workingDirectory: folder, output: TextWriter.Null);
                    await Assert.That(Describe(step)).IsEqualTo("not found");
                }
            });

            // Once the real one is on PATH it runs, not the planted ones.
            var real = Directory.CreateDirectory(Path.Combine(folder, "real")).FullName;
            await Script(real, name + ".cmd", EchoAll);
            await WithPath(real, async () =>
                await Assert.That(Describe(await Sh.Run(name, [], workingDirectory: folder, output: TextWriter.Null))).IsEqualTo("failed 7"));
        }
        finally
        {
            File.Delete(planted);
        }
    });

    [Test]
    public async Task Run_npm_by_its_bare_name_prints_its_version()
    {
        var onPath = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Any(f => File.Exists(Path.Combine(f.Trim('"'), "npm.cmd")));
        Skip.Unless(onPath || Environment.GetEnvironmentVariable("CI") is not null, "npm is not installed");
        using var output = new StringWriter();

        var step = await Sh.Run("npm", ["--version"], timeout: TimeSpan.FromMinutes(1), output: output);

        await Assert.That(Describe(step)).IsEqualTo("ok");
        await Assert.That(Version.TryParse(output.ToString().Trim(), out _)).IsTrue();
    }

    [Test]
    public Task Run_script_timeout_kills_the_tool_it_started() => InFolder(async folder =>
    {
        var tool = await Script(folder, "script.cmd", $"@\"{Child}\" sleep 60000\r\n");

        var step = await Sh.Run(tool, [], timeout: TimeSpan.FromSeconds(1), output: TextWriter.Null);

        await Assert.That(step is ToolTimedOut).IsTrue();
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_full_name_never_finds_a_script_planted_in_the_current_or_working_folder() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        var planted = Path.Combine(Environment.CurrentDirectory, name);
        await File.WriteAllTextAsync(planted, "@exit /b 8\r\n");
        try
        {
            await Script(folder, name, "@exit /b 9\r\n");
            string[] spellings = [name, name.ToUpperInvariant(), $" {name} ", name + ".", name + " . "];

            // A relative PATH entry is the current folder under another name; so is C:name.
            await WithPath($".;{planted[..2]}", async () =>
            {
                foreach (var tool in (string[])[.. spellings, planted[..2] + name])
                {
                    foreach (var workingDirectory in (string?[])[folder, null])
                    {
                        var step = await Sh.Run(tool, [], workingDirectory: workingDirectory, output: TextWriter.Null);
                        await Assert.That($"'{tool}' {Describe(step)}").IsEqualTo($"'{tool}' not found");
                    }
                }
            });

            // Once the real one is on PATH it runs, not the planted ones.
            var real = Directory.CreateDirectory(Path.Combine(folder, "real")).FullName;
            await Script(real, name, EchoAll);
            await WithPath(real, async () =>
            {
                foreach (var tool in spellings)
                {
                    foreach (var workingDirectory in (string?[])[folder, null])
                    {
                        using var output = new StringWriter();
                        var step = await Sh.Run(tool, ["a=b"], workingDirectory: workingDirectory, output: output);
                        await Assert.That($"'{tool}' {Describe(step)} {Lines(output)}").IsEqualTo($"'{tool}' failed 7 [a=b]\n");
                    }
                }
            });
        }
        finally
        {
            File.Delete(planted);
        }
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_full_name_with_a_folder_part_still_starts_a_script_in_the_current_folder() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        var here = Path.Combine(Environment.CurrentDirectory, name);
        await File.WriteAllTextAsync(here, "@exit /b 8\r\n");
        try
        {
            // The one on PATH must not win over an explicit path.
            await Script(folder, name, "@exit /b 9\r\n");
            await WithPath(folder, async () =>
            {
                foreach (var tool in (string[])["./" + name, @".\" + name, @"sub\..\" + name, here])
                {
                    await Assert.That($"{tool} {Describe(await Sh.Run(tool, [], output: TextWriter.Null))}").IsEqualTo($"{tool} failed 8");
                }
            });
        }
        finally
        {
            File.Delete(here);
        }
    });

    [Test]
    [NotInParallel("PATH")]
    public Task Run_full_name_found_in_a_folder_cmd_could_expand_is_refused() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        await Script(folder, name, EchoAll);

        await WithPath(folder, async () =>
            await Assert.That(Describe(await Sh.Run(name, [], output: TextWriter.Null))).IsEqualTo("refused"));
    }, "a%OS%b");

    [Test]
    [NotInParallel("PATH")]
    public Task Run_full_name_takes_the_first_one_on_the_path_even_in_a_quoted_folder() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        var later = Directory.CreateDirectory(Path.Combine(folder, "later")).FullName;
        await Script(folder, name, EchoAll);
        await Script(later, name, "@exit /b 9\r\n");

        await WithPath($"\"{folder}\";{later}", async () =>
            await Assert.That(Describe(await Sh.Run(name, [], output: TextWriter.Null))).IsEqualTo("failed 7"));
    });

    // `sub\x.cmd` means the current folder, as `sub\x` and `sub\x.exe` do, whatever the working directory holds.
    [Test]
    [Arguments(".cmd")]
    [Arguments(".bat")]
    public Task Run_full_name_with_a_relative_folder_never_starts_a_copy_in_the_working_directory(string extension) => InFolder(async folder =>
    {
        var sub = $"isotope-{Guid.NewGuid():N}";
        var here = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, sub)).FullName;
        try
        {
            var file = "x" + extension;
            var planted = Directory.CreateDirectory(Path.Combine(folder, sub)).FullName;
            var rel = Path.Combine(sub, file);
            var full = Path.Combine(here, file);
            string[] spellings =
            [
                rel, rel.ToUpperInvariant(), $" {rel} ", rel + ".", rel + " . ", rel.Replace('\\', '/'), $@".\{rel}", $"./{sub}/{file}", $@"{sub}\\{file}",
                $@"{sub}\.\{file}", $@"{sub}\none\..\{file}", $@"..\{Path.GetFileName(Environment.CurrentDirectory)}\{rel}", full[..2] + rel, full[2..], full,
            ];
            async Task Expect(string expected)
            {
                foreach (var tool in spellings)
                {
                    foreach (var workingDirectory in (string?[])[folder, null])
                    {
                        var step = await Sh.Run(tool, ["a=b"], workingDirectory: workingDirectory, output: TextWriter.Null);
                        await Assert.That($"'{tool}' {workingDirectory} {Describe(step)}").IsEqualTo($"'{tool}' {workingDirectory} {expected}");
                    }
                }
            }

            await Script(planted, file, "@exit /b 9\r\n");
            await Expect("not found");
            await Script(here, file, "@exit /b 8\r\n");
            await Expect("failed 8");
            File.Delete(Path.Combine(planted, file));
            await Expect("failed 8");
        }
        finally
        {
            Directory.Delete(here, recursive: true);
        }
    });

    [Test]
    public Task Run_full_name_with_a_relative_folder_still_runs_in_the_working_directory() => InFolder(async folder =>
    {
        var name = $"isotope-{Guid.NewGuid():N}.cmd";
        var here = Path.Combine(Environment.CurrentDirectory, name);
        await File.WriteAllTextAsync(here, $"@\"{Child}\" cwd\r\n");
        try
        {
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            await Assert.That(Describe(await Sh.Run("./" + name, [], workingDirectory: folder, output: output))).IsEqualTo("ok");
            await Assert.That(Lines(output)).IsEqualTo($"{folder}\n");
        }
        finally
        {
            File.Delete(here);
        }
    });

    // Alone, with no key: the current folder belongs to the whole process.
    [Test]
    [NotInParallel]
    public Task Run_relative_path_from_a_current_folder_cmd_could_expand_is_refused() => InFolder(async folder =>
    {
        await Script(folder, "script.cmd", EchoAll);
        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = folder;
        try
        {
            foreach (var tool in (string[])["./script.cmd", "./script"])
            {
                await Assert.That($"{tool} {Describe(await Sh.Run(tool, [], output: TextWriter.Null))}").IsEqualTo($"{tool} refused");
            }
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }, "a%OS%b");

    // A real share: cmd.exe warns, then runs the script in C:\Windows. Alone, with no key: the current folder
    // belongs to the whole process.
    [Test]
    [NotInParallel]
    public Task Run_script_named_in_full_in_a_network_folder_is_refused() => InFolder(async folder =>
    {
        var share = $@"\\localhost\{folder[0]}${folder[2..]}";
        Skip.Unless(Directory.Exists(share) || Environment.GetEnvironmentVariable("CI") is not null, "no administrative share");
        var tool = await Script(folder, "script.cmd", $"@\"{Child}\" cwd\r\n") + ".cmd";
        using var output = new StringWriter(CultureInfo.InvariantCulture);

        // A script on the share is fine: only the folder it starts in matters.
        var onShare = await Sh.Run(Path.Combine(share, "script.cmd"), [], workingDirectory: folder, output: output);
        await Assert.That($"{Describe(onShare)} {Lines(output)}").IsEqualTo($"ok {folder}\n");
        foreach (var workingDirectory in (string[])[share, share.Replace('\\', '/')])
        {
            var step = await Sh.Run(tool, [], workingDirectory: workingDirectory, output: output);
            await Assert.That($"{workingDirectory} {Describe(step)} {Lines(output)}").IsEqualTo($"{workingDirectory} refused {folder}\n");
        }

        var before = Environment.CurrentDirectory;
        Environment.CurrentDirectory = share;
        try
        {
            foreach (var name in (string[])["./script.cmd", "./script", tool])
            {
                await Assert.That($"{name} {Describe(await Sh.Run(name, [], output: output))} {Lines(output)}").IsEqualTo($"{name} refused {folder}\n");
            }
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    });

    // The file that name means runs (7), or cmd.exe finds none and exits with 1: it cannot open a stream or a \\?\ path.
    [Test]
    public Task Run_script_under_an_odd_spelling_never_starts_its_neighbour() => InFolder(async folder =>
    {
        var file = await Script(folder, "x.cmd", "@exit /b 7\r\n") + ".cmd";
        await File.WriteAllTextAsync(file + ":y.cmd", "@exit /b 9\r\n");
        Directory.CreateDirectory(Path.Combine(folder, "d"));
        await Script(Path.Combine(folder, "d"), "x.cmd", "@exit /b 7\r\n");
        var dotted = $@"\\?\{folder}\d.";
        Directory.CreateDirectory(dotted);
        try
        {
            await File.WriteAllTextAsync(dotted + @"\x.cmd", "@exit /b 9\r\n");
            foreach (var (tool, expected) in new[]
            {
                (file + ".", "failed 7"), (file + @"\.", "failed 7"), (file + "/.", "failed 7"), (file.Replace('\\', '/'), "failed 7"),
                ($@"{folder}\d.\x.cmd", "failed 7"), ($@"\\.\{file}", "failed 7"),
                (file + @"\", "not found"), (file + ":y.cmd", "failed 1"), (dotted + @"\x.cmd", "failed 1"),
            })
            {
                await Assert.That($"{tool} {Describe(await Sh.Run(tool, [], output: TextWriter.Null))}").IsEqualTo($"{tool} {expected}");
            }
        }
        finally
        {
            Directory.Delete(dotted, recursive: true);
        }
    });
}
