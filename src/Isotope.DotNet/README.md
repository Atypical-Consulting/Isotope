# Isotope.DotNet

Short `dotnet` calls for an [Isotope](https://www.nuget.org/packages/Isotope) build. The package brings
`Isotope` in, so one `#:package` line is enough.

**It needs version 0.3.0 or later.** If 0.3.0 is not on
[NuGet](https://www.nuget.org/packages/Isotope.DotNet) yet, the line below does not work.

```csharp
#:package Isotope.DotNet@0.2.0
using Isotope;

return await new MyBuild(args).Run();

partial class MyBuild(string[] args) : IsotopeBuild(args)
{
    string Configuration => Option("Release");   // --configuration

    [Target]
    Cmd Restore() => DotNet.Restore();

    [Target, After(nameof(Restore))]
    Cmd Compile() => DotNet.Build(configuration: Configuration, noRestore: true);

    [Target, After(nameof(Compile))]
    Cmd Test() => DotNet.Test(configuration: Configuration, noBuild: true);
}
```

There are six commands and no more: `Restore`, `Build`, `Test`, `Pack`, `Publish` and `NuGetPush`. Each
returns a `Cmd`: nothing starts until the target runs. An option that has no parameter goes in `extra`:

```csharp
DotNet.Build(extra: ["-p:ContinuousIntegrationBuild=true"])
```

Any other tool runs with `new Cmd("npm", "ci")` or `Sh.Run`. All the parameters, and how to push to
nuget.org without showing the key:
[API reference](https://atypical-consulting.github.io/Isotope/api.html#dotnet).
