namespace Isotope;

/// <summary>
/// The six <c>dotnet</c> commands a build uses most. Each method returns a <see cref="Cmd"/>: nothing starts
/// until a target returns it or <see cref="Sh.Run(Cmd, CancellationToken)"/> runs it.
/// </summary>
/// <remarks>
/// Only the common options have a parameter. Every other one goes in <c>extra</c>, one string per argument:
/// <c>["-p:Version=1.2.3"]</c>, or <c>["-v", "quiet"]</c>.
/// </remarks>
public static class DotNet
{
    /// <summary>Downloads the packages a project needs: <c>dotnet restore</c>.</summary>
    /// <param name="project">
    /// The project, solution or folder to restore. Without it, <c>dotnet</c> looks in the current folder.
    /// </param>
    /// <param name="extra">
    /// More arguments, added last, one string each: <c>["--locked-mode"]</c> fails when a lock file is out of date.
    /// </param>
    /// <returns>The command, not started.</returns>
    public static Cmd Restore(string? project = null, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["restore", .. Value(project), .. extra ?? []]);

    /// <summary>Compiles a project: <c>dotnet build</c>.</summary>
    /// <param name="project">
    /// The project, solution or folder to build. Without it, <c>dotnet</c> looks in the current folder.
    /// </param>
    /// <param name="configuration">
    /// <c>Debug</c> or <c>Release</c>, or one of your own (<c>-c</c>). Without it, <c>dotnet build</c> uses <c>Debug</c>.
    /// </param>
    /// <param name="noRestore">
    /// <see langword="true"/> skips the restore (<c>--no-restore</c>): use it after a target that ran <see cref="Restore"/>.
    /// </param>
    /// <param name="extra">More arguments, added last, one string each: <c>["-p:Version=1.2.3"]</c> sets a property.</param>
    /// <returns>The command, not started.</returns>
    public static Cmd Build(string? project = null, string? configuration = null, bool noRestore = false, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["build", .. Value(project), .. Option("-c", configuration), .. Flag("--no-restore", noRestore), .. extra ?? []]);

    /// <summary>Runs the tests of a project: <c>dotnet test</c>.</summary>
    /// <remarks>
    /// The command is the same under VSTest, the default, and under Microsoft.Testing.Platform, which
    /// <c>global.json</c> turns on with <c>"test": { "runner": "Microsoft.Testing.Platform" }</c>. What you put in
    /// <paramref name="extra"/> is not: each has its own options, such as the one that picks which tests to run.
    /// </remarks>
    /// <param name="project">
    /// The test project, solution or folder. Without it, <c>dotnet</c> looks in the current folder.
    /// </param>
    /// <param name="configuration">
    /// <c>Debug</c> or <c>Release</c>, or one of your own (<c>-c</c>). Without it, <c>dotnet test</c> uses <c>Debug</c>.
    /// </param>
    /// <param name="noBuild">
    /// <see langword="true"/> skips the restore and the build (<c>--no-build</c>): use it after a target that ran
    /// <see cref="Build"/> with the same configuration.
    /// </param>
    /// <param name="extra">
    /// More arguments, added last, one string each. To run only some tests, under VSTest:
    /// <c>["--filter", "FullyQualifiedName~Login"]</c>. With TUnit under Microsoft.Testing.Platform:
    /// <c>["--treenode-filter", "/*/*/LoginTests/*"]</c>. When no test matches, VSTest passes and
    /// Microsoft.Testing.Platform fails.
    /// </param>
    /// <returns>The command, not started.</returns>
    public static Cmd Test(string? project = null, string? configuration = null, bool noBuild = false, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["test", .. Value(project), .. Option("-c", configuration), .. Flag("--no-build", noBuild), .. extra ?? []]);

    /// <summary>Makes the NuGet package of a project: <c>dotnet pack</c>.</summary>
    /// <param name="project">
    /// The project, solution or folder to pack. Without it, <c>dotnet</c> looks in the current folder.
    /// </param>
    /// <param name="configuration">
    /// <c>Debug</c> or <c>Release</c>, or one of your own (<c>-c</c>). Without it, <c>dotnet pack</c> uses <c>Release</c>.
    /// </param>
    /// <param name="noBuild">
    /// <see langword="true"/> skips the restore and the build (<c>--no-build</c>): use it after a target that ran
    /// <see cref="Build"/> with the same configuration.
    /// </param>
    /// <param name="output">The folder the <c>.nupkg</c> goes in (<c>-o</c>). Without it, under the project's <c>bin</c>.</param>
    /// <param name="extra">More arguments, added last, one string each: <c>["-p:Version=1.2.3"]</c> sets a property.</param>
    /// <returns>The command, not started.</returns>
    public static Cmd Pack(string? project = null, string? configuration = null, bool noBuild = false, string? output = null, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["pack", .. Value(project), .. Option("-c", configuration), .. Flag("--no-build", noBuild), .. Option("-o", output), .. extra ?? []]);

    /// <summary>Puts an app and everything it needs to run in one folder: <c>dotnet publish</c>.</summary>
    /// <param name="project">
    /// The project, solution or folder to publish. Without it, <c>dotnet</c> looks in the current folder.
    /// </param>
    /// <param name="configuration">
    /// <c>Debug</c> or <c>Release</c>, or one of your own (<c>-c</c>). Without it, <c>dotnet publish</c> uses
    /// <c>Release</c> for a project on .NET 8 or later.
    /// </param>
    /// <param name="noRestore">
    /// <see langword="true"/> skips the restore (<c>--no-restore</c>): use it after a target that ran <see cref="Restore"/>.
    /// </param>
    /// <param name="output">The folder to publish to (<c>-o</c>). Without it, <c>publish</c> under the project's <c>bin</c>.</param>
    /// <param name="extra">
    /// More arguments, added last, one string each: <c>["-r", "linux-x64"]</c> publishes for that system,
    /// <c>["--no-build"]</c> publishes what <see cref="Build"/> made.
    /// </param>
    /// <returns>The command, not started.</returns>
    public static Cmd Publish(string? project = null, string? configuration = null, bool noRestore = false, string? output = null, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["publish", .. Value(project), .. Option("-c", configuration), .. Flag("--no-restore", noRestore), .. Option("-o", output), .. extra ?? []]);

    /// <summary>
    /// Sends packages to a NuGet server: <c>dotnet nuget push</c>. The API key comes from the <c>NUGET_API_KEY</c>
    /// environment variable.
    /// </summary>
    /// <remarks>
    /// There is no key parameter on purpose: any program on the machine can read another program's arguments, and
    /// they can end up in a log. <c>dotnet</c> reads <c>NUGET_API_KEY</c> by itself, so set that before you start the build.
    /// </remarks>
    /// <param name="package">
    /// The <c>.nupkg</c> to send, or a pattern for several: <c>"artifacts/pkg/*.nupkg"</c>.
    /// </param>
    /// <param name="source">
    /// The server (<c>--source</c>): its address, the full path of a folder, or a source name from
    /// <c>nuget.config</c>. For nuget.org, <c>"https://api.nuget.org/v3/index.json"</c>. Without it,
    /// <c>nuget.config</c> must set <c>defaultPushSource</c>.
    /// </param>
    /// <param name="skipDuplicate">
    /// <see langword="true"/> passes over a version the server already has, instead of failing (<c>--skip-duplicate</c>).
    /// </param>
    /// <param name="extra">More arguments, added last, one string each: <c>["--timeout", "600"]</c>. Never the API key.</param>
    /// <returns>The command, not started.</returns>
    public static Cmd NuGetPush(string package, string? source = null, bool skipDuplicate = false, IReadOnlyList<string>? extra = null) =>
        new("dotnet", ["nuget", "push", package, .. Option("--source", source), .. Flag("--skip-duplicate", skipDuplicate), .. extra ?? []]);

    private static string[] Value(string? value) => value is null ? [] : [value];

    private static string[] Option(string name, string? value) => value is null ? [] : [name, value];

    private static string[] Flag(string name, bool on) => on ? [name] : [];
}
