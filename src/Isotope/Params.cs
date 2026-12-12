namespace Isotope;

/// <summary>Target names and options read from the command line, with an environment fallback.</summary>
/// <remarks>
/// Grammar: target names first, then options. An option is <c>--name value</c>, <c>--name=value</c>,
/// or a bare <c>--flag</c> (<c>Get</c> reads it as <c>"true"</c>, <c>Require</c> as missing).
/// <c>--name</c> takes the next token as its value unless that token starts with <c>--</c>, so a
/// target placed after a flag is read as its value.
/// Option names ignore case; when an option repeats, the last value wins. A bare <c>--</c> ends
/// options: every token after it is a target name, even one that starts with <c>--</c>.
/// </remarks>
public sealed class Params
{
    // A null value is a bare flag: Get reads it as "true", Require as missing.
    private readonly Dictionary<string, string?> options = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, string?> environment;

    /// <summary>Parses <paramref name="args"/>.</summary>
    /// <param name="args">The program's arguments.</param>
    /// <param name="environment">Reads an environment variable; defaults to <see cref="Environment.GetEnvironmentVariable(string)"/>.</param>
    public Params(IReadOnlyList<string> args, Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        this.environment = environment ?? Environment.GetEnvironmentVariable;

        var targets = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--")
            {
                targets.AddRange(args.Skip(i + 1));
                break;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                targets.Add(arg);
                continue;
            }

            var name = arg[2..];
            var equals = name.IndexOf('=', StringComparison.Ordinal);
            if (equals >= 0)
            {
                options[name[..equals]] = name[(equals + 1)..];
            }
            else if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                options[name] = args[++i];
            }
            else
            {
                options[name] = null;
            }
        }

        Targets = targets;
    }

    /// <summary>Target names, in command-line order.</summary>
    public IReadOnlyList<string> Targets { get; }

    /// <summary>
    /// The value of option <paramref name="name"/>, else the environment variable <c>ISOTOPE_&lt;NAME&gt;</c>
    /// (upper case, <c>-</c> becomes <c>_</c>; an empty variable counts as unset), else <see langword="null"/>.
    /// </summary>
    public string? Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (options.TryGetValue(name, out var value))
        {
            return value ?? "true";
        }

        var fromEnvironment = environment("ISOTOPE_" + name.ToUpperInvariant().Replace('-', '_'));
        return string.IsNullOrEmpty(fromEnvironment) ? null : fromEnvironment;
    }

    /// <summary>Like <see cref="Get(string)"/>, returning <paramref name="fallback"/> when there is no value.</summary>
    public string Get(string name, string fallback) => Get(name) ?? fallback;

    /// <summary>
    /// Reads a required option into <paramref name="value"/> and returns <see langword="null"/>, or returns the
    /// <see cref="MissingParameter"/> step when there is no value. It looks where <see cref="Get(string)"/> looks, but
    /// a bare <c>--name</c> or an empty value is missing, even when the environment variable is set.
    /// </summary>
    /// <param name="name">The option's name, without <c>--</c>.</param>
    /// <param name="value">The value, or an empty string when it is missing.</param>
    public MissingParameter? Require(string name, out string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        value = (options.TryGetValue(name, out var given) ? given : Get(name)) ?? "";
        return value.Length == 0 ? new MissingParameter(name) : null;
    }
}
