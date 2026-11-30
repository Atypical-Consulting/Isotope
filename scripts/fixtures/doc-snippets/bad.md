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
