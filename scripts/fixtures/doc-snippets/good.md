# Fixture: two complete blocks (one for Isotope.Mcp), one fragment (#24)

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
