using System.Diagnostics;
using System.Globalization;

// Modes used by ShTests:
//   exit <n>            exit with code n
//   echo-args <a>...    print each argument as [arg] on its own line
//   sleep <ms>          sleep, then exit 0
//   spam <bytes> [n]    write ~bytes of numbered lines, alternating stdout/stderr, then exit n
//   spawn-and-sleep     start a grandchild (sleep 60000), print its PID, sleep 60000
//   spawn-and-exit      start a grandchild (sleep 60000) that inherits stdout/stderr, print its PID, exit 0
//   read-stdin          read stdin to EOF, print "eof"
//   cwd                 print the current directory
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
    case "cwd":
        Console.WriteLine(Environment.CurrentDirectory);
        return 0;
    default:
        Console.Error.WriteLine($"unknown mode {args[0]}");
        return 64;
}
