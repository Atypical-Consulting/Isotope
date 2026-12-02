#:project ../src/Isotope/Isotope.csproj
using Isotope;
return await new Probe(args).Run();
sealed class Probe(string[] args) : IsotopeBuild(args)
{
    protected override IReadOnlyList<Target> Declare()
    {
        Target tool = new("tool", ct => Sh.Run("bash", ["-c", "echo '::warning title=from-tool::printed by the tool'; exit 3"], ct));
        Target check = new("check:a,b 100%", _ => Task.FromResult<Step>(new CheckFailed("x,y:z 50%\n::error::not-a-command")));
        Target missing = new("missing", _ => Task.FromResult<Step>(new ToolNotFound("no\n::warning::injected")));
        Target crash = new("crash", _ => throw new InvalidOperationException("boom"));
        Target after = new("after", _ => Task.FromResult<Step>(new Ok()), tool);
        return [tool, check, missing, crash, after];
    }
}
