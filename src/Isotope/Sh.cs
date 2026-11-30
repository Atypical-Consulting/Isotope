using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Isotope;

/// <summary>Starts external tools.</summary>
public static class Sh
{
    const int TailLines = 20;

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
    /// ponytail: no Windows PATHEXT lookup, so <c>npm</c> must be called as <c>npm.cmd</c> there;
    /// add it when a real build needs it.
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

        using var process = new Process { StartInfo = startInfo };
        var tail = new Queue<string>(TailLines);
        void OnLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is null)
            {
                return;
            }

            // One lock for both streams, and for every run sharing the writer: lines never interleave.
            lock (writer)
            {
                writer.WriteLine(e.Data);
                if (tail.Count == TailLines)
                {
                    tail.Dequeue();
                }

                tail.Enqueue(e.Data);
            }
        }

        process.OutputDataReceived += OnLine;
        process.ErrorDataReceived += OnLine;
        try
        {
            process.Start();
        }
        catch (Win32Exception e) when (e.NativeErrorCode is FileNotFound or PathNotFound)
        {
            return new ToolNotFound(tool);
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            // Also waits for both streams to reach EOF, so every line has been written by now.
            await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Decided before the kill: a cancel arriving while we wait for the tree to die is not the cause.
            var cancelled = ct.IsCancellationRequested;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            return cancelled ? new Cancelled() : new ToolTimedOut(tool, timeout.GetValueOrDefault());
        }

        if (process.ExitCode == 0)
        {
            return new Ok();
        }

        lock (writer)
        {
            return new ToolFailed(tool, process.ExitCode, string.Join('\n', tail));
        }
    }
}
