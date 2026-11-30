namespace Isotope.Tests;

public class ParamsTests
{
    static Params Of(string[] args, string? env = null) => new(args, name => name == "ISOTOPE_CONFIGURATION" ? env : null);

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
}
