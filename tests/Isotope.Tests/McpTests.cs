using Isotope.Mcp;

namespace Isotope.Tests;

public class McpTests
{
    static Target T(string name, Step result, params Target[] dependsOn) => new(name, _ => Task.FromResult(result), dependsOn);

    [Test]
    public async Task Run_without_mcp_returns_what_Build_Run_returns()
    {
        var ok = T("ok", new Ok());
        var failing = T("failing", new ToolFailed("dotnet", 1, ""), ok);
        string[][] cases = [["ok"], ["failing"], ["nope"], ["--configuration", "Debug"]];

        var codes = new List<string>();
        foreach (var args in cases)
            codes.Add($"{await IsotopeMcp.Run(args, ok, failing)}={await Build.Run(args, ok, failing)}");

        await Assert.That(string.Join(" ", codes)).IsEqualTo("0=0 1=1 2=2 2=2");
    }
}
