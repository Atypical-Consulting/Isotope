# Fixture: one complete block, one fragment (#24)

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
