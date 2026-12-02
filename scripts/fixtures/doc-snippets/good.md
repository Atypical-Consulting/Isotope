# Fixture: four complete blocks (two for Isotope.Mcp, one build class), one fragment (#24)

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

A build written as a class, which needs the generator (#81). Its targets could be static and the class
sealed, so it also shows that CA1822 and CA1852 stay silent under the strict analysis level:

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
