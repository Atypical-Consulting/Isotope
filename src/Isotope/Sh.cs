using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Isotope;

/// <summary>Starts external tools.</summary>
public static class Sh
{
    const int TailLines = 20;

    // How long Run keeps reading output once the tool has exited or been killed. A grandchild that
    // inherited stdout/stderr can hold them open indefinitely; what it writes after this is dropped.
    // ponytail: a constant; make it a parameter only when a real tool needs more time.
    const int DrainGraceMs = 2000;

    // ENOENT on Unix and ERROR_FILE_NOT_FOUND on Windows are both 2; Windows says 3 when a folder
    // in the tool's path is missing.
    const int FileNotFound = 2;
    const int PathNotFound = 3;

    /// <summary>
    /// Runs <paramref name="tool"/> with <paramref name="args"/> passed verbatim (no quoting) and
    /// streams every stdout and stderr line to <paramref name="output"/> (default <see cref="Console.Out"/>).
    /// Stdin is closed, so a tool waiting for input sees EOF instead of hanging. When
    /// <paramref name="timeout"/> elapses or <paramref name="ct"/> is cancelled, the whole process tree
    /// is killed and <see cref="ToolTimedOut"/> or <see cref="Cancelled"/> is returned.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException"><paramref name="workingDirectory"/> does not exist.</exception>
    /// <remarks>
    /// On Windows, a <paramref name="tool"/> that is not found as given and does not end with a
    /// <c>PATHEXT</c> extension is tried with <c>.com</c> and <c>.exe</c>, in <c>PATHEXT</c> order: as a
    /// path when it has a folder part, otherwise in the current folder, then in each <c>PATH</c> folder.
    /// So <c>artifacts/bin/app</c> finds <c>app.exe</c>. A <c>.cmd</c> or <c>.bat</c> is never picked:
    /// it runs through <c>cmd.exe</c>, which re-reads its arguments, so it must be named in full.
    /// </remarks>
    [SuppressMessage("Design", "CA1068:CancellationToken parameters must come last",
        Justification = "Targets call Sh.Run(tool, args, ct); the rarer options follow as named arguments.")]
    public static async Task<Step> Run(
        string tool,
        IReadOnlyList<string> args,
        CancellationToken ct = default,
        TimeSpan? timeout = null,
        string? workingDirectory = null,
        TextWriter? output = null)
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

        var writer = output ?? Console.Out;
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

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var tail = new Queue<string>(TailLines);
        var finished = false;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnLine(string? line, TaskCompletionSource closed)
        {
            if (line is null)
            {
                closed.TrySetResult();
                return;
            }

            // One lock for both streams, and for every run sharing the writer: lines never interleave.
            lock (writer)
            {
                // A grandchild still holding the pipe after Run returned: its lines are dropped.
                if (finished)
                {
                    return;
                }

                writer.WriteLine(line);
                if (tail.Count == TailLines)
                {
                    tail.Dequeue();
                }

                tail.Enqueue(line);
            }
        }

        process.OutputDataReceived += (_, e) => OnLine(e.Data, stdoutClosed);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data, stderrClosed);
        process.Exited += (_, _) => exited.TrySetResult();
        bool Started(string fileName)
        {
            startInfo.FileName = fileName;
            try
            {
                return process.Start();
            }
            catch (Win32Exception e) when (e.NativeErrorCode is FileNotFound or PathNotFound)
            {
                return false;
            }
        }

        if (!Started(tool) && !(OperatingSystem.IsWindows() && FindWithPathExt(tool) is { } found && Started(found)))
        {
            return new ToolNotFound(tool);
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
            lock (writer)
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

        lock (writer)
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
    /// Runs <paramref name="command"/> as <see cref="Run(string, IReadOnlyList{string}, CancellationToken, TimeSpan?, string?, TextWriter?)"/>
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

    // CreateProcess appends .exe only to a bare name with no dot (Isotope.Tests has one) and never tries .com.
    // Asked only once the tool is not found as given, so a tool that starts today keeps its search order.
    // .bat and .cmd are left out on purpose: they run through cmd.exe, which re-reads the arguments, so
    // ArgumentList would no longer protect them. Naming npm.cmd in full is the caller's explicit choice.
    static string? FindWithPathExt(string tool)
    {
        var pathExt = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pathExt.Any(e => tool.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var extensions = pathExt
            .Where(e => e.Equals(".COM", StringComparison.OrdinalIgnoreCase) || e.Equals(".EXE", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        // A path is tried as given; a bare name in the current folder, then in each PATH folder.
        IEnumerable<string> folders = tool.IndexOfAny(['/', '\\']) >= 0
            ? [""]
            : (Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Prepend("");
        foreach (var folder in folders)
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(folder.Trim('"'), tool + extension);
                if (File.Exists(candidate))
                {
                    // Full, so CreateProcess starts this file rather than searching for its name again.
                    return Path.GetFullPath(candidate);
                }
            }
        }

        return null;
    }
}
