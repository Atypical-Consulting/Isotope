namespace Isotope.Tests;

public class ParamsTests
{
    private static Params Of(string[] args, string? env = null) => new(args, name => name == "ISOTOPE_CONFIGURATION" ? env : null);

    [Test]
    public async Task Params_targets_then_options_reads_both()
    {
        var p = Of(["test", "pack", "--configuration", "Debug", "--verbose"]);

        await Assert.That(string.Join(",", p.Targets)).IsEqualTo("test,pack");
        await Assert.That(p.Get("configuration")).IsEqualTo("Debug");
        await Assert.That(p.Get("verbose")).IsEqualTo("true");
    }

    [Test]
    [Arguments("--configuration=Debug", null, "Debug")]
    [Arguments("--configuration=", null, "")]
    [Arguments("--configuration=a=b", null, "a=b")]
    [Arguments("--other", "FromEnv", "FromEnv")]
    [Arguments("--configuration=Debug", "FromEnv", "Debug")]
    [Arguments("--other", null, "Release")]
    public async Task Params_value_comes_from_args_then_environment_then_fallback(string arg, string? env, string expected)
    {
        var p = Of([arg], env);

        await Assert.That(p.Get("configuration", "Release")).IsEqualTo(expected);
    }

    [Test]
    public async Task Params_flag_followed_by_option_is_true()
    {
        var p = Of(["--verbose", "--configuration", "Debug"]);

        await Assert.That(p.Get("verbose")).IsEqualTo("true");
        await Assert.That(p.Get("configuration")).IsEqualTo("Debug");
    }

    [Test]
    public async Task Params_unknown_name_without_environment_is_null()
    {
        await Assert.That(Of([]).Get("configuration")).IsNull();
        await Assert.That(Of([]).Targets.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Params_environment_name_is_upper_case_with_underscores()
    {
        string? asked = null;
        var p = new Params([], name => { asked = name; return null; });

        p.Get("nuget-api-key");

        await Assert.That(asked).IsEqualTo("ISOTOPE_NUGET_API_KEY");
    }

    [Test]
    public async Task Params_environment_prefix_starts_the_name()
    {
        string? asked = null;
        var p = new Params([], name => { asked = name; return null; }) { EnvironmentPrefix = "" };

        p.Get("nuget-api-key");

        await Assert.That(asked).IsEqualTo("NUGET_API_KEY");
        await Assert.That(() => new Params([]) { EnvironmentPrefix = null! }).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("ISOTOPE_", "ISOTOPE_{0}_GITHUB_TOKEN")]
    [Arguments("", "{0}_GitHub_Token")]
    [Arguments("", "{0}GITHUBTOKEN")]
    public async Task Params_default_environment_ignores_case_and_underscores(string prefix, string variableFormat)
    {
        var id = "T" + Guid.NewGuid().ToString("N");
        var variable = string.Format(System.Globalization.CultureInfo.InvariantCulture, variableFormat, id);
        Environment.SetEnvironmentVariable(variable, "token");
        try
        {
            await Assert.That(new Params([]) { EnvironmentPrefix = prefix }.Get(id.ToLowerInvariant() + "-git-hub-token")).IsEqualTo("token");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Test]
    public async Task Params_empty_environment_variable_uses_fallback()
    {
        await Assert.That(Of([], env: "").Get("configuration", "Release")).IsEqualTo("Release");
    }

    [Test]
    public async Task Params_default_environment_reads_process_environment()
    {
        var name = "t" + Guid.NewGuid().ToString("N");
        var variable = "ISOTOPE_" + name.ToUpperInvariant();
        Environment.SetEnvironmentVariable(variable, "from-process");
        try
        {
            await Assert.That(new Params([]).Get(name)).IsEqualTo("from-process");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Test]
    public async Task Params_option_names_ignore_case_and_last_wins()
    {
        var p = Of(["--Configuration", "Debug", "--configuration=Release"]);

        await Assert.That(p.Get("CONFIGURATION")).IsEqualTo("Release");
    }

    [Test]
    public async Task Params_bare_double_dash_ends_options()
    {
        var p = Of(["--configuration", "Debug", "--", "test", "--odd"]);

        await Assert.That(string.Join(",", p.Targets)).IsEqualTo("test,--odd");
        await Assert.That(p.Get("configuration")).IsEqualTo("Debug");
        await Assert.That(p.Get("odd")).IsNull();
    }

    [Test]
    [Arguments("--configuration Debug", null, "Debug")]
    [Arguments("--configuration=Debug", "FromEnv", "Debug")]
    [Arguments("--configuration true", null, "true")]
    [Arguments("--configuration=true", null, "true")]
    [Arguments("--configuration --configuration Debug", null, "Debug")]
    [Arguments("--other", "FromEnv", "FromEnv")]
    public async Task Require_option_with_a_value_returns_null_and_the_value(string args, string? env, string expected)
    {
        var missing = Of(args.Split(' '), env).Require("configuration", out var value);

        await Assert.That(missing).IsNull();
        await Assert.That(value).IsEqualTo(expected);
    }

    [Test]
    [Arguments("--other", null, null)] // absent
    [Arguments("--other", "", null)] // absent, empty variable
    [Arguments("--configuration", null, "true")] // bare, last
    [Arguments("--configuration --other", null, "true")] // bare, before another option
    [Arguments("--configuration -- test", null, "true")] // bare, before the end of options
    [Arguments("--configuration", "FromEnv", "true")] // bare: no fallback to the variable
    [Arguments("--configuration Debug --configuration", null, "true")] // the last one wins
    [Arguments("--configuration=", null, "")] // empty
    [Arguments("--configuration ", null, "")] // empty, as its own argument ("--configuration", "")
    [Arguments("--configuration=", "FromEnv", "")] // empty: no fallback to the variable
    [Arguments("--configuration ", "FromEnv", "")] // the same, as its own argument
    public async Task Require_option_without_a_value_returns_MissingParameter(string args, string? env, string? get)
    {
        var p = Of(args.Split(' '), env);

        var missing = p.Require("configuration", out var value);

        await Assert.That(missing).IsEqualTo(new MissingParameter("configuration"));
        await Assert.That(value).IsEqualTo("");
        await Assert.That(p.Get("configuration")).IsEqualTo(get); // Get is unchanged
    }

    [Test]
    public async Task Require_missing_names_the_option_as_passed()
    {
        await Assert.That(Of([]).Require("NuGet-Api-Key", out _)).IsEqualTo(new MissingParameter("NuGet-Api-Key"));
        await Assert.That(() => Of([]).Require(null!, out _)).Throws<ArgumentNullException>();
    }
}
