# Fixture: five complete blocks (two for Isotope.Mcp, one build class, one on two packages), one fragment (#24)

```csharp
#:package Isotope@0.1.0
using Isotope;

Target hello = new("hello", ct => Sh.Run("dotnet", ["--version"], ct));
return await Build.Run(args, hello);
```

A fragment, skipped:

```csharp
Target compile = new("compile", Done, restore);
```

An Isotope.Mcp block, built against src/Isotope.Mcp (#59):

```csharp
#:package Isotope.Mcp@0.1.0
using Isotope;
using Isotope.Mcp;

Target hello = new("hello", ct => Sh.Run("dotnet", ["--version"], ct));
return await IsotopeMcp.Run(args, hello);
```

The directive alone routes it to src/Isotope.Mcp, with no `using Isotope.Mcp;`:

```csharp
#:package Isotope.Mcp@0.1.0
return await Isotope.Mcp.IsotopeMcp.Run(args, new Isotope.Target("hello", ct => Isotope.Sh.Run("dotnet", ["--version"], ct)));
```

A build written as a class, which needs the generator (#81). Its targets could be static, so it
also shows that CA1822 stays silent under the strict analysis level:

```csharp
#:package Isotope@0.1.0
#:property AnalysisLevel=latest-recommended
using Isotope;

return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Restore() => new("dotnet", "restore");

    [Target, After(nameof(Restore))]
    Cmd Compile() => new("dotnet", "build", "--no-restore");
}
```

Two packages in one sample: each `#:package` line is mapped to its own project (#83):

```csharp
#:package Isotope.DotNet@0.1.0
#:package Isotope.Mcp@0.1.0
using Isotope;
using Isotope.Mcp;

Target restore = new("restore", ct => Sh.Run(DotNet.Restore(), ct));
return await IsotopeMcp.Run(args, restore);
```
