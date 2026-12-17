using System.Diagnostics;
using System.Globalization;
using Isotope;
using Isotope.Mcp;

// Modes used by ShTests:
//   exit <n>            exit with code n
//   echo-args <a>...    print each argument as [arg] on its own line
//   lines <a>...        print each argument as it is on its own line
//   run-lines <a>...    Sh.Run itself in `lines` mode, to the console
//   sleep <ms>          sleep, then exit 0
//   spam <bytes> [n]    write ~bytes of numbered lines, alternating stdout/stderr, then exit n
//   spawn-and-sleep     start a grandchild (sleep 60000), print its PID, sleep 60000
//   spawn-and-exit      start a grandchild (sleep 60000) that inherits stdout/stderr, print its PID, exit 0
//   read-stdin          read stdin to EOF, print "eof"
//   cwd                 print the current directory
//   env <name>          print the environment variable's value, or <unset>
//   both <out> <err>    print <out> on stdout and <err> on stderr
//   touch <path>        create an empty file
//   mcp                 serve targets a <- b and a failing one over MCP stdio (IsotopeMcp.Run) while spamming Console.Out (McpTests)
//   build <name>        run a target of a build class: `fails` (BuildTests)
//   class <a>...        run ClassBuild with its own Run (McpTests)
//   mcp-class <a>...    run ClassBuild through IsotopeMcp.Run(IsotopeBuild): --mcp serves it (McpTests)
static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

switch (args[0])
{
    case "exit":
        return Int(args[1]);
    case "echo-args":
        foreach (var arg in args.Skip(1))
        {
            Console.WriteLine($"[{arg}]");
        }
        return 0;
    case "lines":
        foreach (var arg in args.Skip(1))
        {
            Console.WriteLine(arg);
        }
        return 0;
    case "run-lines":
        return (await Sh.Run(Environment.ProcessPath!, ["lines", .. args.Skip(1)])).Value is Ok ? 0 : 1;
    case "sleep":
        Thread.Sleep(Int(args[1]));
        return 0;
    case "spam":
        var line = new string('x', 90);
        for (int i = 0, written = 0; written < Int(args[1]); i++, written += 100)
        {
            (i % 2 == 0 ? Console.Out : Console.Error).WriteLine($"{i:D8} {line}");
        }
        return args.Length > 2 ? Int(args[2]) : 0;
    case "spawn-and-sleep":
        using (var grandchild = Process.Start(Environment.ProcessPath!, ["sleep", "60000"]))
        {
            Console.WriteLine($"grandchild {grandchild.Id}");
        }
        Thread.Sleep(60000);
        return 0;
    case "spawn-and-exit":
        using (var grandchild = Process.Start(Environment.ProcessPath!, ["sleep", "60000"]))
        {
            Console.WriteLine($"grandchild {grandchild.Id}");
        }
        return 0;
    case "read-stdin":
        Console.In.ReadToEnd();
        Console.WriteLine("eof");
        return 0;
    case "env":
        Console.WriteLine(Environment.GetEnvironmentVariable(args[1]) ?? "<unset>");
        return 0;
    case "both":
        Console.Out.WriteLine(args[1]);
        Console.Error.WriteLine(args[2]);
        return args.Length > 3 ? Int(args[3]) : 0;
    case "cwd":
        Console.WriteLine(Environment.CurrentDirectory);
        return 0;
    case "touch":
        File.WriteAllText(args[1], "");
        return 0;
    case "build":
        return new FailingBuild(args[1..]).Run().GetAwaiter().GetResult();
    case "mcp":
        return Mcp().GetAwaiter().GetResult();
    case "class":
        return new ClassBuild(args[1..]).Run().GetAwaiter().GetResult();
    case "mcp-class":
        return McpClass(args[1..]);
    default:
        Console.Error.WriteLine($"unknown mode {args[0]}");
        return 64;
}

// Their own methods, so the other modes stay synchronous and never load the MCP assemblies.
static int McpClass(string[] args) => IsotopeMcp.Run(new ClassBuild(args)).GetAwaiter().GetResult();

static async Task<int> Mcp()
{
    // Starts once Run has redirected Console.Out, or after 1 s if it never does (the bug McpTests
    // catches). No newline: on stdout it would prefix the next JSON-RPC message and break it.
    var stdout = Console.Out;
    _ = Task.Run(async () =>
    {
        for (var waited = 0; waited < 1000 && ReferenceEquals(Console.Out, stdout); waited += 10)
        {
            await Task.Delay(10);
        }

        while (true)
        {
            Console.Write("noise");
            await Task.Delay(10);
        }
    });
    var a = new Target("a", _ => Task.FromResult<Step>(new Ok()));
    // Upper case: --mcp is an option, read ignoring case like every other.
    return await IsotopeMcp.Run(["--MCP"], a, new Target("b", _ => Task.FromResult<Step>(new Ok()), a),
        new Target("fails", _ => Task.FromResult<Step>(new CheckFailed("no"))));
}

// Declared by hand: the generator is not referenced here.
internal sealed class FailingBuild(string[] args) : IsotopeBuild(args)
{
    protected override IReadOnlyList<Target> Declare() => [new("fails", _ => Task.FromResult<Step>(new CheckFailed("no")))];
}
