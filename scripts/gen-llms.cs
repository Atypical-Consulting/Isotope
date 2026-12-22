// Writes the agent-facing copies of the docs site (#56), following llmstxt.org:
//   docs/<page>.html.md  the <main> of each page below, as Markdown
//   docs/llms.txt        a fixed header, then one link per page (title and description from its head)
//   docs/llms-full.txt   every companion, concatenated
// Run it after editing a page: `dotnet run scripts/gen-llms.cs`. CI runs it and fails on any diff.
// A new page is one more entry in `pages`, and its head carries the `alternate` and `describedby` links:
// the script fails, writing nothing for that page, when a page in `pages` lacks them or a page outside it
// links a companion. index.html (the landing page) and 404.html are not converted.
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

const string Site = "https://atypical-consulting.github.io/Isotope/";
string[] pages = ["getting-started.html", "concepts.html", "api.html", "agents.html"];

// Set by `dotnet run`. [CallerFilePath] would be /_/scripts/gen-llms.cs in CI (ContinuousIntegrationBuild).
var scripts = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var docs = Path.Combine(Path.GetDirectoryName(scripts)!, "docs");
var index = new StringBuilder("""
    # Isotope

    > Isotope is a build automation library for .NET 11 and C# 15. A build is one `build.cs` file run with `dotnet run build.cs`: targets are methods of a class, or plain C# records, expected failures are C# 15 `union` values the compiler makes you handle, and the library uses no reflection, so it runs under Native AOT. It ships no tool wrappers except six short `dotnet` calls in a separate package: `Sh.Run(tool, args)` starts any tool with an argument list.

    - Install: put `#:package Isotope@0.6.0` on the first line of `build.cs`; `dotnet run build.cs` restores it from nuget.org. Pre-1.0, a breaking change bumps the minor version.
    - Everything is in the `Isotope` namespace: `Target`, `Step`, `Sh.Run`, `Planner.Plan`, `Executor.Run`, `Reporter.Write`, `Params`, `Build.Run` and their result types, plus `IsotopeBuild`, `[Target]`, `[After]` and `Cmd` to write the build as a class.
    - `Build.Run` exits with 0 when every target succeeded or no target was named (it then lists the targets), 1 when one failed, was skipped, cancelled or crashed, and 2 on a usage error.
    - `Isotope.DotNet`, released with `Isotope` at the same version and starting at 0.3.0, brings `Isotope` in and adds `DotNet`: `Restore`, `Build`, `Test`, `Pack`, `Publish` and `NuGetPush`, each returning a `Cmd`.
    - A build as a class also starts at 0.3.0. With 0.2.0, use `Target` and `Build.Run`.
    - `Isotope.Mcp`, released with `Isotope` at the same version, serves a build to agents over MCP: return `IsotopeMcp.Run(new MyBuild(args))` for a class (0.3.0 or later), or `IsotopeMcp.Run` instead of `Build.Run` for `Target` values, and start `dotnet run build.cs -- --mcp`.
    - Isotope builds itself with the `build.cs` at the root of its repository.

    ## Docs


    """);
var full = new StringBuilder();
var errors = new List<string>();
const string Describedby = "<link rel=\"describedby\" type=\"text/plain\" href=\"llms.txt\">";

// A page that advertises a companion must be in `pages`, so its companion exists.
foreach (var path in Directory.GetFiles(docs, "*.html").Order(StringComparer.Ordinal))
{
    var name = Path.GetFileName(path);
    if (!pages.Contains(name) && File.ReadAllText(path).Contains("type=\"text/markdown\"", StringComparison.Ordinal))
    {
        errors.Add($"docs/{name} links a Markdown companion but is not in the `pages` list of scripts/gen-llms.cs");
    }
}

foreach (var page in pages)
{
    var html = File.ReadAllText(Path.Combine(docs, page)).Replace("\r\n", "\n", StringComparison.Ordinal);
    var main = Regex.Match(html, @"<main[^>]*>(.*)</main>", RegexOptions.Singleline);
    var title = Regex.Match(html, "<title>(.*?) · Isotope</title>");
    var description = Regex.Match(html, "<meta name=\"description\" content=\"([^\"]*)\">");
    foreach (var (found, what) in new[] { (main.Success, "a <main> element"), (title.Success, "a '<title>… · Isotope</title>'"), (description.Success, "a '<meta name=\"description\" content=\"…\">'") })
    {
        if (!found)
        {
            errors.Add($"docs/{page} has no {what}");
        }
    }

    foreach (var link in new[] { $"<link rel=\"alternate\" type=\"text/markdown\" href=\"{page}.md\">", Describedby })
    {
        if (!html.Contains(link, StringComparison.Ordinal))
        {
            errors.Add($"docs/{page} is missing {link} in its head");
        }
    }

    if (errors.Count > 0)
    {
        continue;
    }

    var markdown = $"<!-- Generated from {page} by scripts/gen-llms.cs. Do not edit: edit the page, then run the script. -->\n\n"
        + HtmlToMarkdown.Convert(main.Groups[1].Value, Site + page);
    File.WriteAllText(Path.Combine(docs, page + ".md"), markdown);
    full.Append(full.Length == 0 ? "" : "\n").Append(markdown);
    index.Append("- [").Append(WebUtility.HtmlDecode(title.Groups[1].Value)).Append("](").Append(Site).Append(page)
        .Append(".md): ").Append(WebUtility.HtmlDecode(description.Groups[1].Value)).Append('\n');
}

if (errors.Count > 0)
{
    foreach (var error in errors)
    {
        Console.Error.WriteLine($"error: {error}");
    }

    return 1;
}

index.Append($"""

    ## Source

    - [GitHub repository](https://github.com/Atypical-Consulting/Isotope): the library, its tests and these docs.
    - [build.cs](https://github.com/Atypical-Consulting/Isotope/blob/dev/build.cs): Isotope building, testing and packing itself.
    - [Releases](https://github.com/Atypical-Consulting/Isotope/releases): tagged versions and their notes.
    - [CHANGELOG.md](https://github.com/Atypical-Consulting/Isotope/blob/dev/CHANGELOG.md): what changed in each version.
    - [Isotope on NuGet](https://www.nuget.org/packages/Isotope): the library package.
    - [Isotope.DotNet on NuGet](https://www.nuget.org/packages/Isotope.DotNet): the six `dotnet` commands, released with `Isotope` at the same version.
    - [Isotope.Mcp on NuGet](https://www.nuget.org/packages/Isotope.Mcp): the MCP server package, released with `Isotope` at the same version.

    ## Optional

    - [llms-full.txt]({Site}llms-full.txt): every page above in one file.

    """);
File.WriteAllText(Path.Combine(docs, "llms.txt"), index.ToString());
File.WriteAllText(Path.Combine(docs, "llms-full.txt"), full.ToString());
return 0;

/// <summary>
/// Converts the docs pages' own HTML subset (headings, paragraphs, lists, definition lists, tables,
/// notes and labelled <c>pre</c> blocks) to Markdown. Not a general HTML converter.
/// </summary>
internal static class HtmlToMarkdown
{
    private static readonly Regex Token = new(@"<!--.*?-->|<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>|[^<]+", RegexOptions.Singleline);

    public static string Convert(string html, string pageUrl)
    {
        var w = new Writer(new Uri(pageUrl));
        foreach (Match m in Token.Matches(html))
        {
            if (m.Value.StartsWith("<!--", StringComparison.Ordinal))
            {
                continue;
            }

            if (!m.Groups[2].Success)
            {
                w.Text(WebUtility.HtmlDecode(m.Value));
            }
            else if (m.Groups[1].Value == "/")
            {
                w.Close(m.Groups[2].Value.ToLowerInvariant());
            }
            else
            {
                w.Open(m.Groups[2].Value.ToLowerInvariant(), m.Groups[3].Value);
            }
        }
        return w.Finish();
    }

    private sealed class Writer(Uri page)
    {
        private readonly StringBuilder output = new();
        private readonly StringBuilder inline = new();
        private readonly Stack<string> links = new();
        private readonly List<List<string>> rows = [];
        private string prefix = "";
        private string lastKind = "";
        private string? skipping;
        private int skipDepth;
        private string? preLabel;
        private bool inCode, inQuote, inDt;
        private string dt = "";

        public void Open(string tag, string attributes)
        {
            if (skipping is not null) { if (tag == skipping) { skipDepth++; } return; }
            if (preLabel is not null)
            {
                return;
            }

            var cls = Attribute(attributes, "class");
            switch (tag)
            {
                case "nav" or "caption": skipping = tag; skipDepth = 1; break;
                case "h1" or "h2" or "h3" or "h4": Flush(); prefix = new string('#', tag[1] - '0') + " "; break;
                case "p": Flush(); break;
                case "div": Flush(); inQuote |= cls.Split(' ').Contains("note"); break;
                case "pre":
                    Flush();
                    preLabel = Attribute(attributes, "data-label") is { Length: > 0 } label ? label : cls == "sig" ? "sig" : "";
                    break;
                case "li": Flush(); prefix = "- "; break;
                case "dt": Flush(); inDt = true; break;
                case "dd": Flush(); prefix = $"- `{dt}`: "; break;
                case "table": Flush(); rows.Clear(); break;
                case "tr": rows.Add([]); break;
                case "th" or "td": inline.Clear(); break;
                case "code": if (!inDt) { inline.Append('`'); inCode = true; } break;
                case "strong" or "b": inline.Append("**"); break;
                case "em" or "i": inline.Append('*'); break;
                case "a": links.Push(Attribute(attributes, "href")); inline.Append('['); break;
                default: break;
            }
        }

        public void Close(string tag)
        {
            if (skipping is not null) { if (tag == skipping && --skipDepth == 0) { skipping = null; } return; }
            if (preLabel is not null && tag != "pre")
            {
                return;
            }

            switch (tag)
            {
                case "h1" or "h2" or "h3" or "h4" or "p" or "li" or "dd": Flush(); prefix = ""; break;
                case "ul" or "ol" or "dl": Flush(); prefix = ""; lastKind = ""; break;
                case "div": Flush(); inQuote = false; break;
                case "pre": Pre(); break;
                case "dt": dt = Collapse(inline.ToString()).Trim(); inline.Clear(); inDt = false; break;
                case "th" or "td": rows[^1].Add(Collapse(inline.ToString()).Trim().Replace("|", "\\|", StringComparison.Ordinal)); inline.Clear(); break;
                case "table": Table(); break;
                case "code": if (!inDt) { inline.Append('`'); inCode = false; } break;
                case "strong" or "b": inline.Append("**"); break;
                case "em" or "i": inline.Append('*'); break;
                case "a": inline.Append("](").Append(new Uri(page, links.Pop()).AbsoluteUri).Append(')'); break;
                default: break;
            }
        }

        public void Text(string text)
        {
            if (skipping is not null)
            {
                return;
            }

            if (preLabel is not null) { inline.Append(text); return; }
            if (!inCode && !inDt)
            {
                text = Regex.Replace(text, @"[\\`*_\[\]<]", @"\$0");
            }

            inline.Append(text);
        }

        public string Finish()
        {
            Flush();
            return output.Append('\n').ToString();
        }

        private void Flush()
        {
            var text = Collapse(inline.ToString()).Trim();
            inline.Clear();
            if (text.Length > 0)
            {
                var kind = prefix.StartsWith("- ", StringComparison.Ordinal) ? "item" : "block";
                Emit(kind, (inQuote ? "> " : "") + prefix + text);
                prefix = "";
            }
        }

        private void Pre()
        {
            var code = inline.ToString().TrimEnd('\n');
            inline.Clear();
            var language = preLabel switch
            {
                "build.cs" or "C#" or "sig" => "csharp",
                var l when l!.StartsWith("Example", StringComparison.Ordinal) => "csharp",
                "Shell" => "bash",
                "GitHub Actions" => "yaml",
                _ => "text",
            };
            var title = preLabel is "" or "sig" ? "" : $" title=\"{preLabel}\"";
            Emit("block", $"```{language}{title}\n{code}\n```");
            preLabel = null;
        }

        private void Table()
        {
            var lines = new List<string>();
            for (var i = 0; i < rows.Count; i++)
            {
                lines.Add("| " + string.Join(" | ", rows[i]) + " |");
                if (i == 0)
                {
                    lines.Add("|" + string.Concat(rows[0].Select(_ => " --- |")));
                }
            }
            Emit("block", string.Join('\n', lines));
        }

        private void Emit(string kind, string block)
        {
            if (output.Length > 0)
            {
                output.Append(kind == "item" && lastKind == "item" ? "\n" : "\n\n");
            }

            output.Append(block);
            lastKind = kind;
        }

        private static string Collapse(string s) => Regex.Replace(s, @"\s+", " ");

        private static string Attribute(string attributes, string name) =>
            WebUtility.HtmlDecode(Regex.Match(attributes, $"\\s{name}=\"([^\"]*)\"").Groups[1].Value);
    }
}
