# Fixture: complete blocks that do not compile (#24)

```csharp
#:package Isotope@0.1.0
using Isotope;

Target hello = new("hello", ct => Sh.Run("dotnet", ["--version"], ct));
return await Build.Rnu(args, hello);
```

Uses Isotope.Mcp under a core-only directive: built against src/Isotope, as a reader would (#59).

```csharp
#:package Isotope@0.1.0
using Isotope.Mcp;

return await IsotopeMcp.Run(args);
```

A build class whose target names one that does not exist (#81):

```csharp
#:package Isotope@0.1.0
using Isotope;

return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target, After("Restor")]
    Cmd Compile() => new("dotnet", "build");
}
```

And one whose targets wait for each other:

```csharp
#:package Isotope@0.1.0
using Isotope;

return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target, After(nameof(Test))]
    Cmd Compile() => new("dotnet", "build");

    [Target, After(nameof(Compile))]
    Cmd Test() => new("dotnet", "test");
}
```

And a class derived from a build class, which would lose its own targets:

```csharp
#:package Isotope@0.1.0
using Isotope;

return await new Nightly(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Cmd Compile() => new("dotnet", "build");
}

partial class Nightly(string[] args) : MyBuild(args)
{
    [Target]
    Cmd Extra() => new("dotnet", "test");
}
```
