using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Isotope;

/// <summary>Starts external tools.</summary>
public static partial class Sh
{
    private const int TailLines = 20;

    // How long Run keeps reading output once the tool has exited or been killed. A grandchild that
    // inherited stdout/stderr can hold them open indefinitely; what it writes after this is dropped.
    // ponytail: a constant; make it a parameter only when a real tool needs more time.
    private const int DrainGraceMs = 2000;

    // ENOENT on Unix and ERROR_FILE_NOT_FOUND on Windows are both 2; Windows says 3 when a folder
    // in the tool's path is missing.
    private const int FileNotFound = 2;
    private const int PathNotFound = 3;

    // Windows: the file exists but is not a program, such as the Unix `gradlew` next to `gradlew.bat`.
    private const int BadExeFormat = 193;

    // Windows runs a .cmd or .bat through cmd.exe, which reads the whole command line again with its own
    // rules. ProcessStartInfo.ArgumentList quotes for the C runtime only, so it protects nothing there.
    // Plain is all that a script picked by its bare name may receive: no character cmd.exe, or a script
    // using %1, %~1, `for` or `call`, reads as anything but itself.
    private static readonly SearchValues<char> Plain =
        SearchValues.Create(" +-./0123456789:@ABCDEFGHIJKLMNOPQRSTUVWXYZ\\_abcdefghijklmnopqrstuvwxyz~");

    // A line break ends the command, a NUL cuts it short; no script needs the others.
    private static readonly char[] Controls = [.. Enumerable.Range(0, 0xA0).Select(i => (char)i).Where(char.IsControl)];

    // What cmd.exe could run or expand. A script named in full receives the rest as it always did, so `gradlew.bat -Pa=b` works.
    private static readonly SearchValues<char> Dangerous = SearchValues.Create([.. "\"&|<>^%!()", .. Controls]);

    // Quoted in the path, & and () are plain text to cmd.exe; these are not.
    private static readonly SearchValues<char> DangerousInPath = SearchValues.Create([.. "\"^%!", .. Controls]);

    // Windows drops trailing dots and spaces, so `x.cmd. ` starts x.cmd. Refusing too much is fine here.
    [GeneratedRegex("""\.(cmd|bat)[\s.\p{Cc}\\/]*($|:)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptName();

    /// <summary>
    /// Runs <paramref name="tool"/> with <paramref name="args"/> passed verbatim (no quoting) and
    /// streams every stdout line to <paramref name="output"/> (default <see cref="Console.Out"/>) and every
    /// stderr line to <paramref name="errorOutput"/> (default <paramref name="output"/>). The tool inherits
    /// the build's environment, changed by <paramref name="environment"/>: each entry sets a variable, or
    /// removes it when its value is <see langword="null"/>; the build's own environment never changes.
    /// Stdin is closed, so a tool waiting for input sees EOF instead of hanging. When
    /// <paramref name="timeout"/> elapses or <paramref name="ct"/> is cancelled, the whole process tree
    /// is killed and <see cref="ToolTimedOut"/> or <see cref="Cancelled"/> is returned. With <paramref name="echo"/>
    /// (by default, when <paramref name="output"/> is the console), <c>&gt; tool arg1 arg2</c> is written to the output
    /// before the tool starts, so a log says which command printed the lines under it: never pass a secret as an
    /// argument, use <paramref name="environment"/>. A writer you pass gets only the tool's lines unless you ask.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException"><paramref name="workingDirectory"/> does not exist.</exception>
    /// <remarks>
    /// On Windows, a <paramref name="tool"/> that is not found as given and does not end with a
    /// <c>PATHEXT</c> extension is tried with <c>.com</c> and <c>.exe</c>, in <c>PATHEXT</c> order: as a
    /// path when it has a folder part, otherwise in the current folder, then in each <c>PATH</c> folder.
    /// So <c>artifacts/bin/app</c> finds <c>app.exe</c>. Only then <c>.bat</c> and <c>.cmd</c> are tried, as
    /// a path or in the <c>PATH</c> folders, never in the current one: <c>npm</c> finds <c>npm.cmd</c>.
    /// <c>npm.cmd</c> in full is also looked up in the absolute <c>PATH</c> folders only. Write <c>./x.cmd</c> for a
    /// script in the current folder: a relative path never means <paramref name="workingDirectory"/>. No script
    /// starts in a folder that begins with <c>\\</c> (a network folder), where <c>cmd.exe</c> would move to
    /// <c>C:\Windows</c>: that is a <see cref="CheckFailed"/> too.
    /// A script runs through <c>cmd.exe</c>, which reads its arguments again, so one it could run or expand
    /// (<c>" &amp; | &lt; &gt; ^ % ! ( )</c> or a control character) starts nothing and returns
    /// <see cref="CheckFailed"/>. A script named without its extension takes only ASCII letters, digits, spaces
    /// and <c>+ - . / : @ \ _ ~</c>, not an empty argument or one ending with <c>\</c>.
    /// </remarks>
    [SuppressMessage("Design", "CA1068:CancellationToken parameters must come last",
        Justification = "Targets call Sh.Run(tool, args, ct); the rarer options follow as named arguments.")]
    public static async Task<Step> Run(
        string tool,
        IReadOnlyList<string> args,
        CancellationToken ct = default,
        TimeSpan? timeout = null,
        string? workingDirectory = null,
        TextWriter? output = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        TextWriter? errorOutput = null,
        bool? echo = null)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(args);
        if (workingDirectory is not null && !Directory.Exists(workingDirectory))
        {
            // Checked here: Unix would report it as ENOENT, indistinguishable from a missing tool.
            throw new DirectoryNotFoundException($"Working directory '{workingDirectory}' does not exist.");
        }

        if (ct.IsCancellationRequested)
        {
            return new Cancelled();
        }

        // Armed before the tool starts, so an invalid timeout throws without leaving a process behind.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout is { } limit)
        {
            stop.CancelAfter(limit);
        }

        if (OperatingSystem.IsWindows() && RefuseScript(tool, args, workingDirectory, namedInFull: true) is { } unsafeScript)
        {
            return unsafeScript;
        }

        var writer = output ?? Console.Out;
        var errorWriter = errorOutput ?? writer;
        if (echo ?? output is null)
        {
            lock (writer)
            {
                writer.WriteLine("> " + string.Join(' ', args.Prepend(tool).Select(arg => arg.Length == 0 || arg.Any(char.IsWhiteSpace) ? $"\"{arg}\"" : arg)));
            }
        }

        var startInfo = new ProcessStartInfo(tool)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory ?? "",
        };
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string?>())
        {
            if (value is null)
            {
                startInfo.Environment.Remove(name);
            }
            else
            {
                startInfo.Environment[name] = value;
            }
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var tail = new Queue<string>(TailLines);
        var finished = false;
        // Guards tail and finished. Taken before a writer's lock, never after: no two runs wait on each other.
        var gate = new object();
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnLine(string? line, TextWriter target, TaskCompletionSource closed)
        {
            if (line is null)
            {
                closed.TrySetResult();
                return;
            }

            lock (gate)
            {
                // A grandchild still holding the pipe after Run returned: its lines are dropped.
                if (finished)
                {
                    return;
                }

                // Every run sharing a writer locks it: lines never interleave.
                lock (target)
                {
                    target.WriteLine(line);
                }

                if (tail.Count == TailLines)
                {
                    tail.Dequeue();
                }

                tail.Enqueue(line);
            }
        }

        process.OutputDataReceived += (_, e) => OnLine(e.Data, writer, stdoutClosed);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data, errorWriter, stderrClosed);
        process.Exited += (_, _) => exited.TrySetResult();
        bool Started(string fileName)
        {
            startInfo.FileName = fileName;
            try
            {
                return process.Start();
            }
            catch (Win32Exception e) when (e.NativeErrorCode is FileNotFound or PathNotFound
                || (e.NativeErrorCode == BadExeFormat && OperatingSystem.IsWindows() && FindWithPathExt(fileName) is not null))
            {
                return false;
            }
        }

        // cmd.exe reads a script's name a second time, from workingDirectory: only a full path makes it run the
        // file found here, and never one that a checked-out repository planted.
        var script = OperatingSystem.IsWindows() && IsScript(tool);
        if (script || !Started(tool))
        {
            var found = script ? FindScript(tool) : OperatingSystem.IsWindows() ? FindWithPathExt(tool) : null;
            if (found is not null && RefuseScript(found, args, workingDirectory, namedInFull: script) is { } unsafeFound)
            {
                return unsafeFound;
            }

            if (found is null || !Started(found))
            {
                return new ToolNotFound(tool);
            }
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            // The exit alone: a grandchild that inherited stdout/stderr can keep the streams open long after.
            await exited.Task.WaitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!process.HasExited)
        {
            // Decided before the kill: a cancel arriving while we wait for the tree to die is not the cause.
            var cancelled = ct.IsCancellationRequested;
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is AggregateException or Win32Exception or InvalidOperationException)
            {
                // A tree member that cannot be killed, or the tool exiting meanwhile: still a timeout or cancel.
            }

            // Bounded like the drain: a survivor of the kill can hold the streams open too.
            await Task.WhenAll(exited.Task, stdoutClosed.Task, stderrClosed.Task)
                .WaitAsync(TimeSpan.FromMilliseconds(DrainGraceMs))
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            lock (gate)
            {
                finished = true;
            }

            return cancelled ? new Cancelled() : new ToolTimedOut(tool, timeout.GetValueOrDefault());
        }
        catch (OperationCanceledException)
        {
            // The tool exited before the timeout or cancel fired: its exit code is the result.
        }

        // Lines still in flight when the tool exited reach the writer, unless a grandchild keeps the pipe open.
        await Task.WhenAll(stdoutClosed.Task, stderrClosed.Task)
            .WaitAsync(TimeSpan.FromMilliseconds(DrainGraceMs))
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        lock (gate)
        {
            finished = true;
            if (process.ExitCode == 0)
            {
                return new Ok();
            }

            return new ToolFailed(tool, process.ExitCode, string.Join('\n', tail));
        }
    }

    /// <summary>
    /// Runs <paramref name="tool"/> as <see cref="Run(string, IReadOnlyList{string}, CancellationToken, TimeSpan?, string?, TextWriter?, IReadOnlyDictionary{string, string?}?, TextWriter?, bool?)"/>
    /// does, without echoing it, and returns its stdout as lines, blank ones dropped, with its step: a non-zero exit is a
    /// <see cref="ToolFailed"/> to read, not a failure of the caller. Stderr goes to <paramref name="errorOutput"/>
    /// (default <see cref="Console.Error"/>), never into the lines.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException"><paramref name="workingDirectory"/> does not exist.</exception>
    [SuppressMessage("Design", "CA1068:CancellationToken parameters must come last",
        Justification = "As Sh.Run: Sh.Capture(tool, args, ct); the rarer options follow as named arguments.")]
    public static async Task<(Step Step, IReadOnlyList<string> Lines)> Capture(
        string tool,
        IReadOnlyList<string> args,
        CancellationToken ct = default,
        TimeSpan? timeout = null,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        TextWriter? errorOutput = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        var step = await Run(tool, args, ct, timeout, workingDirectory, output, environment, errorOutput ?? Console.Error, echo: false).ConfigureAwait(false);
        return (step, [.. output.ToString().Split('\n').Where(line => !string.IsNullOrWhiteSpace(line))]);
    }

    /// <summary>
    /// Runs <paramref name="command"/> as <see cref="Run(string, IReadOnlyList{string}, CancellationToken, TimeSpan?, string?, TextWriter?, IReadOnlyDictionary{string, string?}?, TextWriter?, bool?)"/>
    /// does, with its default options.
    /// </summary>
    public static Task<Step> Run(Cmd command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return Run(command.Tool, command.Args, ct);
    }

    /// <summary>
    /// Runs <paramref name="commands"/> one after the other and stops at the first that is not
    /// <see cref="Ok"/>, returning its step. An empty list is a <see cref="CheckFailed"/>: a file pattern
    /// that matched nothing must not pass for success.
    /// </summary>
    public static async Task<Step> Run(IReadOnlyList<Cmd> commands, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (ct.IsCancellationRequested)
        {
            return new Cancelled();
        }

        foreach (var command in commands)
        {
            var step = await Run(command, ct).ConfigureAwait(false);
            if (step is not Ok)
            {
                return step;
            }
        }

        return commands.Count == 0 ? new CheckFailed("no command to run") : new Ok();
    }

    // Whether Windows could start a .cmd or .bat for this name. A quote or a NUL ends the name, and Windows
    // resolves it first, so `x.cmd\sub\..` starts x.cmd. A lone quote lets the next argument be the name.
    private static bool IsScript(string tool) =>
        tool.Trim() == "\"" || tool.Split('"', '\0').Any(part =>
            ScriptName().IsMatch(part) || (part.Trim() is { Length: > 0 } name && ScriptName().IsMatch(Path.GetFullPath(name))));

    // Null when tool is not a script, or when cmd.exe cannot misread its path or arguments. The reason gives
    // an argument's position, never its text: it may be a secret, and reasons reach logs and annotations.
    private static CheckFailed? RefuseScript(string tool, IReadOnlyList<string> args, string? workingDirectory, bool namedInFull)
    {
        if (!IsScript(tool))
        {
            return null;
        }

        CheckFailed Refused(string what, string why) => new($"'{tool}' was not started: cmd.exe could misread {what} ({why})");
        static string Code(char c) => $"character U+{(int)c:X4}";

        if (tool.AsSpan().IndexOfAny(DangerousInPath) is >= 0 and var inPath)
        {
            return Refused("its path", Code(tool[inPath]));
        }

        // cmd.exe cannot start in a network folder: it warns, then runs the script in C:\Windows instead.
        if (Path.GetFullPath(workingDirectory ?? Environment.CurrentDirectory).StartsWith(@"\\", StringComparison.Ordinal))
        {
            return new($"'{tool}' was not started: cmd.exe cannot run it in a folder that starts with \\\\");
        }

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var at = namedInFull ? arg.AsSpan().IndexOfAny(Dangerous) : arg.AsSpan().IndexOfAnyExcept(Plain);
            if (at >= 0)
            {
                return Refused($"argument {i + 1}", Code(arg[at]));
            }

            // A script reading "%~1" drops an empty argument, and passes "dir\" on with its quote escaped.
            if (!namedInFull && (arg.Length == 0 || arg.EndsWith('\\')))
            {
                return Refused($"argument {i + 1}", arg.Length == 0 ? "it is empty" : "it ends with a backslash");
            }
        }

        return null;
    }

    private static bool IsPath(string tool) => tool.IndexOfAny(['/', '\\']) >= 0;

    private static IEnumerable<string> PathFolders() => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(folder => folder.Trim('"'));

    // For a script named in full, as FindWithPathExt does for `npm` and `sub\x`: a name in the PATH folders, a path
    // in the current folder. CreateProcess starts there too, not in workingDirectory. Trimmed as ProcessStartInfo does.
    private static string? FindScript(string tool)
    {
        var name = tool.Trim();
        IEnumerable<string> candidates = IsPath(name)
            ? [name]
            : PathFolders().Select(folder => Path.Combine(folder, name)).Where(Path.IsPathFullyQualified);
        return candidates.FirstOrDefault(File.Exists) is { } found ? Path.GetFullPath(found) : null;
    }

    // CreateProcess appends .exe only to a bare name with no dot (Isotope.Tests has one) and never tries .com.
    // Asked only once the tool is not found as given, so a tool that starts today keeps its search order.
    private static string? FindWithPathExt(string tool)
    {
        var pathExt = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pathExt.Any(e => tool.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        IEnumerable<string> Candidates(string[] folders, string[] extensions) =>
            from folder in folders
            from e in pathExt
            where extensions.Contains(e, StringComparer.OrdinalIgnoreCase)
            select Path.Combine(folder, tool + e);

        // A path is tried as given; a bare name in the current folder, then in each PATH folder.
        var isPath = IsPath(tool);
        string[] folders = isPath ? [""] : ["", .. PathFolders()];

        // Every folder for .com and .exe first: a script is only found where nothing was before. Never one in
        // the current folder, where a checked-out repository could plant it, nor under that folder's other
        // names (`.` in PATH, `C:npm`).
        var candidates = Candidates(folders, [".com", ".exe"])
            .Concat(Candidates(folders, [".bat", ".cmd"]).Where(candidate => isPath || Path.IsPathFullyQualified(candidate)));

        // Full, so Windows starts this file rather than searching for its name again.
        return candidates.FirstOrDefault(File.Exists) is { } found ? Path.GetFullPath(found) : null;
    }
}
