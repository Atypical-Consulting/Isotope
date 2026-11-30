namespace Isotope.Mcp;

/// <summary>The entry point of a build program that can also serve its targets over MCP.</summary>
public static class IsotopeMcp
{
    /// <summary>
    /// Without <c>--mcp</c> in <paramref name="args"/>, runs the build exactly as
    /// <see cref="Build.Run(string[], Target[])"/> does and returns its exit code.
    /// </summary>
    public static async Task<int> Run(string[] args, params Target[] targets)
    {
        ArgumentNullException.ThrowIfNull(args);
        return await Build.Run(args, targets).ConfigureAwait(false);
    }
}
