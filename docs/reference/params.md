# `Params`

Reads target names and options from the command line, with an environment-variable fallback. No
attributes and no reflection: a value is read where it is used.

```csharp
public sealed class Params
{
    public Params(IReadOnlyList<string> args, Func<string, string?>? environment = null); // default Environment.GetEnvironmentVariable
    public IReadOnlyList<string> Targets { get; }
    public string? Get(string name);
    public string Get(string name, string fallback);
}
```

## Grammar

Target names first, then options:

| Token | Meaning |
|---|---|
| `test` | a target name |
| `--configuration Debug` | option `configuration` = `Debug` |
| `--configuration=Debug` | the same |
| `--verbose` | option `verbose` = `"true"` (a bare flag, or one followed by another `--` token) |

`--name` takes the next token as its value unless that token starts with `--`. So
`--verbose test` reads `test` as the value of `verbose`: put target names first (`Build.Run`
reports options with no target as an error). Option names ignore
case; when an option repeats, the last value wins.

## Lookup order

`Get(name)` returns the first of:

1. the option `--name` from the arguments;
2. the environment variable `ISOTOPE_<NAME>`, upper case with `-` turned into `_`
   (`nuget-api-key` reads `ISOTOPE_NUGET_API_KEY`); an empty variable counts as unset;
3. `null`, or `fallback` with `Get(name, fallback)`.

Pass `environment` to replace the environment lookup, for example in a test.

## Example

```csharp
var p = new Params(["test", "pack", "--configuration", "Debug", "--verbose"]);

var targets = p.Targets;           // ["test", "pack"]
p.Get("configuration");            // "Debug"
p.Get("verbose");                  // "true"
p.Get("output", "artifacts");      // ISOTOPE_OUTPUT if set, else "artifacts"
```

Values are strings. Parse them where you use them (`int.Parse(p.Get("retries", "3"),
CultureInfo.InvariantCulture)`); a missing required value can be returned as a
`MissingParameter` step from the target that needs it.
