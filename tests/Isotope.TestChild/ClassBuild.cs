#pragma warning disable CA1822 // a target is an instance method by default, as a user writes it
using Isotope;

/// <summary>The build class of the <c>class</c> and <c>mcp-class</c> modes. Its first two targets print to standard output.</summary>
internal partial class ClassBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    private Cmd Say() => new(Environment.ProcessPath!, "echo-args", "said by a tool");

    [Target, After(nameof(Say))]
    private Step Print()
    {
        Console.WriteLine("printed by a target");
        return new Ok();
    }

    [Target, After(nameof(Print))]
    private Step CheckCoverage() => new CheckFailed("no coverage report");

    [Target, After(nameof(Print))]
    private Step Push()
    {
        if (Require("api-key", out _) is { } missing)
        {
            return missing;
        }

        return new Ok();
    }
}
