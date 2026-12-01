// Spike #66: generate typed CLI argument builders from an installed tool's help text.
//   dotnet run wrap.cs -- gen <tool>... [--depth N]   writes out/<Tool>.g.cs and out/<tool>.model.json
//   dotnet run wrap.cs -- score [golden.json|holdout.json]  compares out/*.model.json with a labelled sample
// Only ever runs `<tool> [sub...] --help`, `-h` (when --help is a man page), `<tool> --version` and
// the global-options command a help text points to. Help output is data.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var dir = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Directory.GetCurrentDirectory();
var outDir = Path.Combine(dir, "out");
Directory.CreateDirectory(outDir);

if (args.Length > 0 && args[0] == "score")
{
    return Score.Run(Path.Combine(dir, args.Length > 1 ? args[1] : "golden.json"), outDir);
}
if (args.Length < 2 || args[0] != "gen")
{
    Console.Error.WriteLine("usage: wrap.cs gen <tool>... [--depth N] | score");
    return 2;
}

var depth = 2;
var tools = new List<string>();
for (var i = 1; i < args.Length; i++)
{
    if (args[i] == "--depth") { depth = int.Parse(args[++i], CultureInfo.InvariantCulture); }
    else { tools.Add(args[i]); }
}

using var gate = new SemaphoreSlim(8);
foreach (var tool in tools)
{
    var sw = Stopwatch.StartNew();
    var gen = new Generator(tool, depth, gate);
    var root = await gen.Discover();
    var version = (await Help.Run(tool, ["--version"])).Split('\n')[0].Trim();
    if (version.Length == 0 || version.Contains("unknown", StringComparison.OrdinalIgnoreCase) || version.StartsWith("error", StringComparison.OrdinalIgnoreCase))
    {
        version = (await Help.Run(tool, ["version", "--client"])).Split('\n')[0].Trim(); // kubectl
    }
    var discoverMs = sw.ElapsedMilliseconds;
    var code = Emit.File(tool, version, root);
    File.WriteAllText(Path.Combine(outDir, Emit.Pascal(tool) + ".g.cs"), code);
    File.WriteAllText(Path.Combine(outDir, tool + ".model.json"), Model.Json(tool, version, root));
    var lines = code.Count(c => c == '\n');
    Console.WriteLine($"{tool}\t{version}\tcommands={Cmd.Count(root)}\thelp-calls={gen.Calls}\toptions={Cmd.OptionCount(root)}\tlines={lines}\tms={sw.ElapsedMilliseconds} (discovery {discoverMs})");
}
return 0;

enum Kind { Flag, Optional, Value, Uncertain }

sealed class Opt
{
    public List<string> Names { get; } = [];
    public string Emit { get; set; } = "";
    public Kind Kind { get; set; }
    public bool Repeatable { get; set; }
    public string? NegName { get; set; }
    public string? Type { get; set; }
    public List<string> Values { get; } = [];
    public string Description { get; set; } = "";
    public bool Negatable => NegName is not null;

    public static string Bare(string name) => name.TrimStart('-').Replace("[no-]", "", StringComparison.Ordinal);
    public bool Has(string bare) => Names.Any(n => Bare(n) == bare);
}

sealed class Cmd
{
    public List<string> Path { get; } = [];
    public string Summary { get; set; } = "";
    public List<Opt> Options { get; set; } = [];
    public List<Cmd> Children { get; } = [];
    public static int Count(Cmd c) => 1 + c.Children.Sum(Count);
    public static int OptionCount(Cmd c) => c.Options.Count + c.Children.Sum(OptionCount);
}

static class Help
{
    static readonly Regex Ansi = new(@"\x1b\[[0-9;?]*[A-Za-z]");
    static readonly Regex Overstrike = new(@".\x08");

    public static async Task<string> Run(string tool, IReadOnlyList<string> arguments)
    {
        var psi = new ProcessStartInfo(tool)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        };
        foreach (var a in arguments) { psi.ArgumentList.Add(a); }
        psi.Environment["NO_COLOR"] = "1";
        psi.Environment["COLUMNS"] = "120";
        psi.Environment["MANWIDTH"] = "120";
        psi.Environment["MANPAGER"] = "cat";
        psi.Environment["PAGER"] = "cat";
        psi.Environment["GIT_PAGER"] = "cat";
        psi.Environment["DOTNET_NOLOGO"] = "1";
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        psi.Environment["GH_PROMPT_DISABLED"] = "1";
        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { p.Kill(true); return ""; }
        var text = await stdout + "\n" + await stderr;
        text = Overstrike.Replace(Ansi.Replace(text, ""), "");
        return text.Replace("\r", "", StringComparison.Ordinal);
    }
}

sealed class Generator(string tool, int maxDepth, SemaphoreSlim gate)
{

    readonly Dictionary<string, Task<List<Opt>>> _globals = [];
    int _calls;
    public int Calls => _calls;

    static readonly Regex GlobalPointer = new(@"Use ""(?<cmd>[^""]+ options)"" for a list of global");

    public Task<Cmd> Discover() => Visit([], 0);

    async Task<string> Ask(IReadOnlyList<string> arguments)
    {
        await gate.WaitAsync();
        try { Interlocked.Increment(ref _calls); return await Help.Run(tool, arguments); }
        finally { gate.Release(); }
    }

    async Task<Cmd> Visit(List<string> path, int depth)
    {
        var text = await Ask([.. path, "--help"]);
        // A --help that opens a man page (git) also has a short -h form: read both.
        if (Parser.IsManPage(text)) { text += "\n" + await Ask([.. path, "-h"]); }
        var cmd = new Cmd { Summary = Parser.Summary(text) };
        cmd.Path.AddRange(path);
        cmd.Options = Parser.Options(text, tool);
        var pointer = GlobalPointer.Match(text);
        if (pointer.Success)
        {
            Task<List<Opt>> globals;
            lock (_globals)
            {
                var key = pointer.Groups["cmd"].Value;
                if (!_globals.TryGetValue(key, out globals!))
                {
                    var words = key.Split(' ').Skip(1).ToList();
                    _globals[key] = globals = Ask(words).ContinueWith(t => Parser.Options(t.Result, tool), TaskScheduler.Default);
                }
            }
            foreach (var g in await globals)
            {
                if (!cmd.Options.Any(o => o.Names.Intersect(g.Names).Any())) { cmd.Options.Add(g); }
            }
        }
        if (depth < maxDepth)
        {
            var subs = Parser.Commands(text).Where(s => s != "help").Distinct().ToList();
            var children = await Task.WhenAll(subs.Select(s => Visit([.. path, s], depth + 1)));
            // A subcommand whose help is the parent's again (unknown command) carries nothing new.
            cmd.Children.AddRange(children.Where(c => c.Options.Count > 0 || c.Children.Count > 0));
        }
        return cmd;
    }
}

static class Parser
{
    static readonly Regex HeaderLine = new(@"^(?<ind>[ \t]*)(?<hdr>-[^\s,|].*?)(?:(?:\s{2,}|\t)(?<desc>\S.*))?$");
    static readonly Regex Alias = new(@"^(?<name>--?(?:\[no-\])?[\w.?][\w.\-]*)(?<rest>.*)$");
    static readonly Regex CommandHeader = new(@"^(?=\S).*\bcommands?\b.*:\s*$|^[A-Z][A-Z ]*COMMANDS\s*$", RegexOptions.IgnoreCase);
    static readonly Regex SectionEnd = new(@"^\S.*\b(options|flags|usage|examples?|arguments|learn more)\b", RegexOptions.IgnoreCase);
    static readonly Regex CommandEntry = new(@"^\s+(?<name>[a-z][\w-]*)\*?(?:,\s*[\w-]+)*:?(?:\s{2,}|\t)\S");
    static readonly Regex CommandList = new(@"^\s+[a-z][\w-]*(?:,\s*[a-z][\w-]*)+,?\s*$");
    static readonly Regex SynToken = new(@"(?<![\w-])(?<name>--?[A-Za-z][\w.-]*)(?:(?:\s+|=)<(?<val>[^>]+)>|\[=?<(?<opt>[^>]+)>\])?");
    static readonly Regex SynRepeatGroup = new(@"\((?<name>--?[\w-]+)(?:[^()]|\([^()]*\))*\)\.\.\.");
    static readonly Regex SynRepeatNested = new(@"(?<name>--[\w-]+)\s*<[^>]+>\s*\[\s*(?:-\w\|)?\k<name>\b");
    static readonly Regex DescNeg = new(@"(?:disabled|negated|turned off) (?:with|by|using) (?:-\S/)?(?<name>--[\w-]+)|opposite of (?<name>--[\w-]+)");
    static readonly Regex DescRepeat = new(@"multiple times|more than once|more than one -|multiple (?:\S+ )?(?:flags?|globs?|options?)\b|can be (?:provided|specified|given|used) multiple", RegexOptions.IgnoreCase);
    static readonly Regex DescEnum = new(@"\[possible values: (?<v>[^\]]+)\]|(?:allowed|supported|possible) values (?:are|for this flag are)|one of:|\((?<q>""[^""]+""(?:,\s*""[^""]+"")+)\)|\((?<p>\w+(?:\|\w+)+)\)", RegexOptions.IgnoreCase);

    public static bool IsManPage(string text) => text.Contains("\nNAME\n", StringComparison.Ordinal) && text.Contains("SYNOPSIS", StringComparison.Ordinal);

    public static string Summary(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        var d = lines.FindIndex(l => l == "Description:");
        if (d >= 0 && d + 1 < lines.Count) { return lines[d + 1]; }
        return lines.FirstOrDefault(l => l.Length > 0 && !l.StartsWith("usage", StringComparison.OrdinalIgnoreCase)) ?? "";
    }

    public static List<string> Commands(string text)
    {
        var result = new List<string>();
        var inSection = false;
        foreach (var line in text.Split('\n'))
        {
            if (CommandHeader.IsMatch(line))
            {
                inSection = !line.Contains("ALIAS", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inSection) { continue; }
            if (SectionEnd.IsMatch(line)) { inSection = false; continue; }
            var m = CommandEntry.Match(line);
            if (m.Success) { result.Add(m.Groups["name"].Value); continue; }
            if (CommandList.IsMatch(line))
            {
                result.AddRange(line.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
        return result;
    }

    static int Indent(string line)
    {
        var n = 0;
        foreach (var c in line)
        {
            if (c == ' ') { n++; }
            else if (c == '\t') { n = (n / 8 + 1) * 8; }
            else { break; }
        }
        return n;
    }

    // Splits "-c, --configuration <X>" or "-S|--save" at top level only (not inside <>, [], ()).
    static List<string> SplitAliases(string header)
    {
        var parts = new List<string>();
        var depth = 0;
        var cur = new StringBuilder();
        for (var i = 0; i < header.Length; i++)
        {
            var c = header[i];
            if (c is '<' or '[' or '(') { depth++; }
            if (c is '>' or ']' or ')') { depth--; }
            if (depth == 0 && (c == '|' || (c == ',' && i + 1 < header.Length && header[i + 1] == ' ')))
            {
                parts.Add(cur.ToString().Trim());
                cur.Clear();
                continue;
            }
            cur.Append(c);
        }
        parts.Add(cur.ToString().Trim());
        return parts;
    }

    static Opt? ParseHeader(string header)
    {
        var opt = new Opt();
        var bestKind = Kind.Flag;
        string? placeholder = null;
        foreach (var part in SplitAliases(header))
        {
            var m = Alias.Match(part);
            if (!m.Success && part.StartsWith("-<", StringComparison.Ordinal)) { continue; } // git man "-<number>"
            if (!m.Success) { return null; }
            var name = m.Groups["name"].Value.TrimEnd('.');
            var rest = m.Groups["rest"].Value.Trim();
            if (m.Groups["name"].Value.EndsWith("...", StringComparison.Ordinal) || rest.EndsWith("...", StringComparison.Ordinal))
            {
                opt.Repeatable = true;
                rest = rest.EndsWith("...", StringComparison.Ordinal) ? rest[..^3].Trim() : rest;
            }
            if (name.Contains("[no-]", StringComparison.Ordinal)) { opt.NegName = name.Replace("[no-]", "no-", StringComparison.Ordinal); }
            name = name.Replace("[no-]", "", StringComparison.Ordinal);
            opt.Names.Add(name);
            var kind = Kind.Flag;
            string? ph = null;
            if (rest.Length == 0) { }
            else if (rest.StartsWith('=') && rest.EndsWith(':'))
            {
                // kubectl: --name=default:
                var def = rest[1..^1].Trim('\'');
                if (def is "true" or "false") { opt.NegName = name + "=false"; }
                else
                {
                    kind = Kind.Value;
                    if (def.StartsWith('[')) { opt.Repeatable = true; }
                    else if (Regex.IsMatch(def, @"^-?\d+$")) { opt.Type = "int"; }
                    else if (Regex.IsMatch(def, @"^-?\d+\.\d+$")) { opt.Type = "float"; }
                    else if (Regex.IsMatch(def, @"^\d+(ms|s|m|h)$")) { opt.Type = "duration"; }
                }
            }
            else if (rest is "[=true|false]") { opt.NegName = name + "=false"; }
            else if (rest.StartsWith("[=", StringComparison.Ordinal) || rest.StartsWith("[<", StringComparison.Ordinal)) { kind = Kind.Optional; ph = rest.Trim('[', ']', '='); }
            else if (rest.StartsWith('=')) { kind = Kind.Value; ph = rest[1..]; }
            else if (rest.StartsWith('<')) { kind = Kind.Value; ph = rest; }
            else if (!rest.Contains(' ', StringComparison.Ordinal) || rest.StartsWith('(')) { kind = Kind.Value; ph = rest; }
            else { return null; }
            if (kind > bestKind || (kind == bestKind && kind != Kind.Flag && (opt.Emit.Length == 0 || (name.StartsWith("--", StringComparison.Ordinal) && !opt.Emit.StartsWith("--", StringComparison.Ordinal))))) { bestKind = kind; placeholder = ph; opt.Emit = name; }
        }
        if (opt.Names.Count == 0) { return null; }
        opt.Kind = bestKind;
        if (opt.Emit.Length == 0 || bestKind == Kind.Flag)
        {
            opt.Emit = opt.Names.FirstOrDefault(n => n.StartsWith("--", StringComparison.Ordinal)) ?? opt.Names.OrderByDescending(n => n.Length).First();
        }
        if (placeholder is not null) { TypeFromPlaceholder(opt, placeholder); }
        return opt;
    }

    static void TypeFromPlaceholder(Opt opt, string ph)
    {
        var p = ph.Trim('<', '>', '[', ']', '=').Trim();
        if (p.Length == 0) { return; }
        switch (p)
        {
            case "int" or "int8" or "int16" or "int32" or "int64" or "uint" or "uint8" or "uint16" or "uint32" or "uint64":
            case "N" or "n" or "NUM" or "num" or "NUMBER" or "number" or "COUNT" or "count":
                opt.Type = "int"; return;
            case "float" or "float32" or "float64" or "decimal":
                opt.Type = "float"; return;
            case "duration" or "DURATION" or "TIMESPAN":
                opt.Type = "duration"; return;
            case "bool":
                opt.Kind = Kind.Flag; opt.NegName = opt.Emit + "=false"; return;
            case "list" or "stringArray" or "strings" or "stringSlice" or "map" or "stringToString" or "ints" or "uints":
                opt.Repeatable = true; return;
        }
        if (p.Contains('|', StringComparison.Ordinal) && !p.Contains(' ', StringComparison.Ordinal) && !p.Contains(':', StringComparison.Ordinal))
        {
            opt.Type = "enum";
            opt.Values.AddRange(p.Split('|'));
        }
    }

    public static List<Opt> Options(string text, string tool)
    {
        var lines = text.Replace("\t", "        ", StringComparison.Ordinal).Split('\n');
        var opts = new List<Opt>();
        for (var i = 0; i < lines.Length; i++)
        {
            var m = HeaderLine.Match(lines[i]);
            if (!m.Success) { continue; }
            var opt = ParseHeader(m.Groups["hdr"].Value.TrimEnd());
            if (opt is null) { continue; }
            var ind = Indent(lines[i]);
            // Cobra/docker indent long-only headers deeper than "-x, --long" ones: a line that parses as a
            // header and starts left of this option's description column is the next option.
            var descCol = m.Groups["desc"].Success ? m.Groups["desc"].Index : ind + 1;
            var desc = new StringBuilder(m.Groups["desc"].Value);
            var j = i + 1;
            for (; j < lines.Length; j++)
            {
                if (lines[j].Trim().Length == 0)
                {
                    var next = Array.FindIndex(lines, j, l => l.Trim().Length > 0);
                    if (next < 0 || Indent(lines[next]) <= ind) { break; }
                    continue;
                }
                if (Indent(lines[j]) <= ind) { break; }
                if (Indent(lines[j]) < descCol && HeaderLine.Match(lines[j]) is { Success: true } h && ParseHeader(h.Groups["hdr"].Value.TrimEnd()) is not null) { break; }
                desc.Append(' ').Append(lines[j].Trim());
            }
            i = j - 1;
            opt.Description = Regex.Replace(desc.ToString(), @"\s+", " ").Trim();
            Merge(opts, opt);
        }
        Synopsis(text, opts);
        Examples(text, tool, opts);
        foreach (var o in opts) { FromDescription(o); }
        PairNegations(opts);
        return opts.Where(o => !o.Has("help") && !o.Has("h") && !o.Has("?")).ToList();
    }

    static void Merge(List<Opt> opts, Opt opt)
    {
        var existing = opts.FirstOrDefault(o => o.Names.Any(n => opt.Names.Contains(n) && n.StartsWith("--", StringComparison.Ordinal)));
        if (existing is null) { opts.Add(opt); return; }
        // Same option seen twice (man page and -h): keep the union of evidence.
        foreach (var n in opt.Names.Where(n => !existing.Names.Contains(n))) { existing.Names.Add(n); }
        if (opt.Kind > existing.Kind) { existing.Kind = opt.Kind; existing.Emit = opt.Emit; }
        existing.Repeatable |= opt.Repeatable;
        existing.NegName ??= opt.NegName;
        existing.Type ??= opt.Type;
        if (existing.Values.Count == 0) { existing.Values.AddRange(opt.Values); }
        if (existing.Description.Length < opt.Description.Length) { existing.Description = opt.Description; }
    }

    static Opt? Find(List<Opt> opts, string name) => opts.FirstOrDefault(o => o.Names.Contains(name));

    // Usage/synopsis lines: "[--omit <dev|optional|peer> [--omit <...> ...]]", "[(--trailer <token>...)...]".
    static void Synopsis(string text, List<Opt> opts)
    {
        var syn = new StringBuilder();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith('[') || t.StartsWith("usage:", StringComparison.OrdinalIgnoreCase) || t.StartsWith("or:", StringComparison.Ordinal)
                || (i > 0 && lines[i - 1].Trim().Equals("usage:", StringComparison.OrdinalIgnoreCase)))
            {
                syn.Append(' ').Append(t);
            }
        }
        var s = syn.ToString();
        foreach (Match m in SynToken.Matches(s))
        {
            var name = m.Groups["name"].Value.TrimEnd('.', '-');
            var bare = Opt.Bare(name);
            if (bare.StartsWith("no-", StringComparison.Ordinal))
            {
                var pos = Find(opts, "--" + bare[3..]);
                if (pos is not null) { pos.NegName ??= name; continue; }
            }
            var o = Find(opts, name);
            if (o is null)
            {
                if (bare.StartsWith("no-", StringComparison.Ordinal) && Find(opts, name) is null && opts.Any(x => x.NegName == name)) { continue; }
                o = new Opt { Emit = name, Kind = Kind.Flag };
                o.Names.Add(name);
                opts.Add(o);
            }
            if (m.Groups["val"].Success && o.Kind is Kind.Flag or Kind.Uncertain)
            {
                o.Kind = Kind.Value;
                o.Emit = name;
                TypeFromPlaceholder(o, m.Groups["val"].Value);
            }
            else if (m.Groups["opt"].Success && o.Kind == Kind.Flag) { o.Kind = Kind.Optional; }
            else if (m.Groups["val"].Success && o.Type is null) { TypeFromPlaceholder(o, m.Groups["val"].Value); }
        }
        foreach (Match m in SynRepeatGroup.Matches(s)) { Find(opts, m.Groups["name"].Value)?.Repeatable = true; }
        foreach (Match m in SynRepeatNested.Matches(s)) { Find(opts, m.Groups["name"].Value)?.Repeatable = true; }
    }

    // "$ gh pr create --reviewer a --reviewer b": the same option twice in one example line.
    static void Examples(string text, string tool, List<Opt> opts)
    {
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim();
            if (!t.StartsWith("$ ", StringComparison.Ordinal) && !t.StartsWith(tool + " ", StringComparison.Ordinal)) { continue; }
            foreach (var g in Regex.Matches(t, @"(?<![\w-])(--[\w-]+)(?=[ =]|$)").GroupBy(m => m.Value).Where(g => g.Count() > 1))
            {
                Find(opts, g.Key)?.Repeatable = true;
            }
        }
    }

    static void FromDescription(Opt o)
    {
        var d = o.Description;
        var neg = DescNeg.Match(d);
        if (neg.Success && o.NegName is null) { o.NegName = neg.Groups["name"].Value; }
        if (o.Kind != Kind.Flag && DescRepeat.IsMatch(d)) { o.Repeatable = true; }
        if (o.Kind != Kind.Flag && o.Type is null)
        {
            var e = DescEnum.Match(d);
            if (e.Success)
            {
                o.Type = "enum";
                if (e.Groups["v"].Success) { o.Values.AddRange(e.Groups["v"].Value.Split(',', StringSplitOptions.TrimEntries)); }
                if (e.Groups["q"].Success) { o.Values.AddRange(e.Groups["q"].Value.Split(',', StringSplitOptions.TrimEntries).Select(v => v.Trim('"'))); }
                if (e.Groups["p"].Success) { o.Values.AddRange(e.Groups["p"].Value.Split('|')); }
            }
        }
    }

    // --x and --no-x (or "--verify: opposite of --no-verify") become one negatable option.
    static void PairNegations(List<Opt> opts)
    {
        foreach (var o in opts.ToList())
        {
            if (!opts.Contains(o)) { continue; }
            foreach (var name in o.Names.Where(n => n.StartsWith("--", StringComparison.Ordinal)).ToList())
            {
                var bare = Opt.Bare(name);
                var counterpart = bare.StartsWith("no-", StringComparison.Ordinal) ? "--" + bare[3..] : "--no-" + bare;
                var other = opts.FirstOrDefault(x => x != o && x.Names.Contains(counterpart));
                if (other is null && o.NegName is not null) { other = opts.FirstOrDefault(x => x != o && x.Names.Contains(o.NegName)); counterpart = o.NegName; }
                if (other is null) { continue; }
                var (keep, drop) = opts.IndexOf(o) < opts.IndexOf(other) ? (o, other) : (other, o);
                keep.NegName ??= keep == o ? counterpart : name;
                opts.Remove(drop);
                break;
            }
        }
    }
}

static class Emit
{
    static readonly HashSet<string> Keywords = ["abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"];

    public static string Pascal(string s)
    {
        var sb = new StringBuilder();
        foreach (var part in Regex.Split(s, @"[^A-Za-z0-9]+").Where(p => p.Length > 0))
        {
            sb.Append(char.ToUpperInvariant(part[0])).Append(part[1..]);
        }
        var r = sb.ToString();
        return r.Length == 0 ? "X" : char.IsDigit(r[0]) ? "_" + r : r;
    }

    static string Camel(string s)
    {
        var p = Pascal(s);
        return p.StartsWith('_') ? p : char.ToLowerInvariant(p[0]) + p[1..];
    }

    static string Xml(string s) => s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    static string Lit(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    static string Doc(string s) => Xml(s.Length > 400 ? s[..400] + "..." : s);

    public static string File(string tool, string version, Cmd root)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"// Generated by isotope-wrap (spike #66) from `{tool}` {version}. Regenerate on upgrade.");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System.Globalization;");
        sb.AppendLine("namespace Wrapped");
        sb.AppendLine("{");
        Class(sb, tool, root, Pascal(tool), 1);
        sb.AppendLine("}");
        return sb.ToString();
    }

    static void Class(StringBuilder sb, string tool, Cmd cmd, string name, int level)
    {
        var pad = new string(' ', level * 4);
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}/// <summary>{Doc(cmd.Summary)}</summary>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}public static partial class {name}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}{{");
        var used = new HashSet<string>(StringComparer.Ordinal) { name };
        if (cmd.Options.Count > 0 || cmd.Children.Count == 0) { Method(sb, cmd, "Invoke", level + 1); used.Add("Invoke"); }
        foreach (var child in cmd.Children)
        {
            var n = Pascal(child.Path[^1]);
            while (!used.Add(n)) { n += "Command"; }
            if (child.Children.Count > 0) { Class(sb, tool, child, n, level + 1); }
            else { Method(sb, child, n, level + 1); }
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}}}");
    }

    static void Method(StringBuilder sb, Cmd cmd, string name, int level)
    {
        var pad = new string(' ', level * 4);
        var names = new HashSet<string>(StringComparer.Ordinal) { "rawArgs", "a", "i", "item" };
        var ps = new List<(Opt O, string P)>();
        foreach (var o in cmd.Options)
        {
            var p = Camel(Opt.Bare(o.Emit));
            if (p.Length == 0) { p = "opt"; }
            var baseName = p;
            for (var k = 2; !names.Add(p); k++) { p = baseName + k.ToString(CultureInfo.InvariantCulture); }
            ps.Add((o, p));
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}/// <summary>{Doc(cmd.Summary)}</summary>");
        foreach (var (o, p) in ps)
        {
            var extra = o.Values.Count > 0 ? " Allowed: " + string.Join(", ", o.Values) + "." : "";
            sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}/// <param name=\"{p}\">{Doc(o.Description + extra)}</param>");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}/// <param name=\"rawArgs\">Arguments appended verbatim (positionals, anything not modelled).</param>");
        var sig = ps.Select(x => $"{ParamType(x.O)} {Id(x.P)} = {Default(x.O)}").Append("IEnumerable<string>? rawArgs = null");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}public static IReadOnlyList<string> {name}({string.Join(", ", sig)})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}{{");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}    List<string> a = [{string.Join(", ", cmd.Path.Select(Lit))}];");
        foreach (var (o, p) in ps) { sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}    {Body(o, Id(p), p)}"); }
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}    if (rawArgs is not null) a.AddRange(rawArgs);");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}    return a;");
        sb.AppendLine(CultureInfo.InvariantCulture, $"{pad}}}");
    }

    static string Id(string p) => Keywords.Contains(p) ? "@" + p : p;

    static string ParamType(Opt o) => o switch
    {
        { Kind: Kind.Flag, Repeatable: true } => "int",
        { Kind: Kind.Flag, Negatable: true } => "bool?",
        { Kind: Kind.Flag } => "bool",
        { Kind: Kind.Value, Repeatable: true } => "IEnumerable<string>?",
        { Kind: Kind.Value, Type: "int" } => "long?",
        { Kind: Kind.Value, Type: "float" } => "double?",
        { Kind: Kind.Value, Type: "duration" } => "TimeSpan?",
        _ => "string?", // value, enum, optional, uncertain
    };

    static string Default(Opt o) => ParamType(o) switch { "int" => "0", "bool" => "false", _ => "null" };

    static string Body(Opt o, string id, string p)
    {
        var e = Lit(o.Emit);
        return ParamType(o) switch
        {
            "int" => $"for (var i = 0; i < {id}; i++) a.Add({e});",
            "bool?" => $"if ({id} is bool {p}V) a.Add({p}V ? {e} : {Lit(o.NegName!)});",
            "bool" => $"if ({id}) a.Add({e});",
            "IEnumerable<string>?" => $"if ({id} is not null) foreach (var item in {id}) {{ a.Add({e}); a.Add(item); }}",
            "long?" => $"if ({id} is long {p}V) {{ a.Add({e}); a.Add({p}V.ToString(CultureInfo.InvariantCulture)); }}",
            "double?" => $"if ({id} is double {p}V) {{ a.Add({e}); a.Add({p}V.ToString(CultureInfo.InvariantCulture)); }}",
            "TimeSpan?" => $"if ({id} is TimeSpan {p}V) {{ a.Add({e}); a.Add(((long){p}V.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + \"ms\"); }}",
            // Optional value (and uncertain kind): "" means the bare option, otherwise --name=value.
            _ when o.Kind is Kind.Optional or Kind.Uncertain => $"if ({id} is not null) a.Add({id}.Length == 0 ? {e} : {e} + \"=\" + {id});",
            _ => $"if ({id} is not null) {{ a.Add({e}); a.Add({id}); }}",
        };
    }
}

static class Model
{
    public static string Json(string tool, string version, Cmd root)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("tool", tool);
            w.WriteString("version", version);
            w.WriteStartArray("commands");
            Write(w, root);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    static void Write(Utf8JsonWriter w, Cmd c)
    {
        w.WriteStartObject();
        w.WriteString("command", string.Join(' ', c.Path));
        w.WriteStartArray("options");
        foreach (var o in c.Options)
        {
            w.WriteStartObject();
            w.WriteStartArray("names");
            foreach (var n in o.Names) { w.WriteStringValue(n); }
            w.WriteEndArray();
            w.WriteString("emit", o.Emit);
            if (o.NegName is not null) { w.WriteString("negName", o.NegName); }
            w.WriteString("kind", o.Kind.ToString().ToLowerInvariant());
            w.WriteBoolean("repeatable", o.Repeatable);
            w.WriteBoolean("negatable", o.Negatable);
            if (o.Type is null) { w.WriteNull("type"); } else { w.WriteString("type", o.Type); }
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        foreach (var ch in c.Children) { Write(w, ch); }
    }
}

static class Score
{
    public static int Run(string goldenPath, string outDir)
    {
        using var golden = JsonDocument.Parse(System.IO.File.ReadAllText(goldenPath));
        var models = new Dictionary<string, JsonDocument>();
        var rows = new List<string>();
        var fails = new List<string>();
        foreach (var cli in golden.RootElement.GetProperty("options").EnumerateArray().GroupBy(o => o.GetProperty("cli").GetString()!))
        {
            var path = Path.Combine(outDir, cli.Key + ".model.json");
            if (!System.IO.File.Exists(path)) { rows.Add($"| {cli.Key} | (no model) | | |"); continue; }
            var model = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            models[cli.Key] = model;
            int ok = 0, kindOk = 0, n = 0;
            foreach (var g in cli)
            {
                n++;
                var cmd = g.GetProperty("command").GetString()!;
                var name = g.GetProperty("option").GetString()!;
                var found = Lookup(model, cmd, name);
                string expect = Label(g), got = found is { } f ? Label(f) : "missing";
                if (found is { } ff && ff.GetProperty("kind").GetString() == g.GetProperty("kind").GetString()) { kindOk++; }
                if (expect == got) { ok++; }
                else { fails.Add($"| {cli.Key} | {cmd} | {name} | {expect} | {got} |"); }
            }
            var version = model.RootElement.GetProperty("version").GetString();
            rows.Add($"| {cli.Key} | {version} | {n} | {ok}/{n} = {100.0 * ok / n:F0}% | {kindOk}/{n} |");
        }
        Console.WriteLine("| CLI | version | sampled | fully correct | kind only |");
        Console.WriteLine("|---|---|---|---|---|");
        rows.ForEach(Console.WriteLine);
        Console.WriteLine();
        Console.WriteLine("| CLI | command | option | golden | generated |");
        Console.WriteLine("|---|---|---|---|---|");
        fails.ForEach(Console.WriteLine);
        foreach (var m in models.Values) { m.Dispose(); }
        return 0;
    }

    static string Label(JsonElement e)
    {
        var type = e.GetProperty("type").ValueKind == JsonValueKind.Null ? "-" : e.GetProperty("type").GetString();
        return $"{e.GetProperty("kind").GetString()}{(e.GetProperty("repeatable").GetBoolean() ? " rep" : "")}{(e.GetProperty("negatable").GetBoolean() ? " neg" : "")} {type}";
    }

    static JsonElement? Lookup(JsonDocument model, string cmd, string name)
    {
        foreach (var c in model.RootElement.GetProperty("commands").EnumerateArray())
        {
            if (c.GetProperty("command").GetString() != cmd) { continue; }
            foreach (var o in c.GetProperty("options").EnumerateArray())
            {
                var names = o.GetProperty("names").EnumerateArray().Select(n => Opt.Bare(n.GetString()!)).ToList();
                if (o.TryGetProperty("negName", out var neg)) { names.Add(Opt.Bare(neg.GetString()!.Split('=')[0])); }
                if (names.Contains(name)) { return o; }
            }
        }
        return null;
    }
}
