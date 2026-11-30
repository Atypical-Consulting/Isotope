using System.Diagnostics;

namespace Isotope;

/// <summary>Starts external tools.</summary>
public static class Sh
{
    const int TailLines = 20;

    /// <summary>
    /// Runs <paramref name="tool"/> with <paramref name="args"/> passed verbatim (no quoting) and
    /// streams every stdout and stderr line to <paramref name="output"/> (default <see cref="Console.Out"/>).
    /// </summary>
    public static async Task<Step> Run(
        string tool,
        IReadOnlyList<string> args,
        TimeSpan? timeout = null,
        string? workingDirectory = null,
        TextWriter? output = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(args);
        var writer = output ?? Console.Out;

        var startInfo = new ProcessStartInfo(tool)
        {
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
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Also waits for both streams to reach EOF, so every line has been written by now.
        await process.WaitForExitAsync(ct).ConfigureAwait(false);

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
