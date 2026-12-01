// Trivial harness: calls the generated builder for the golden-sample command and prints the arguments.
using Wrapped;

IReadOnlyList<string> built =
#if TOOL_Dotnet
    Dotnet.Build(configuration: "Release", noRestore: true);
if (string.Join(' ', built) != "build --configuration Release --no-restore") { return 1; }
#elif TOOL_Gh
    Gh.Pr.Create(title: "t", draft: true, reviewer: ["a", "b"], dryRun: false);
#elif TOOL_Git
    Git.Commit(message: ["msg"], all: true, verify: false, gpgSign: "");
#elif TOOL_Docker
    Docker.Run(rm: true, publish: ["8080:80"], cpus: 1.5, rawArgs: ["alpine"]);
#elif TOOL_Kubectl
    Kubectl.Get(output: "json", allNamespaces: true, chunkSize: 500, @namespace: "default", rawArgs: ["pods"]);
#elif TOOL_Cargo
    Cargo.Build(release: true, jobs: 4, verbose: 2, package: "");
#elif TOOL_Npm
    Npm.Install(saveDev: true, omit: ["dev"], audit: false);
#elif TOOL_Rg
    Rg.Invoke(regexp: ["foo"], hidden: true, afterContext: 2, rawArgs: ["src"]);
#endif
Console.WriteLine(string.Join(' ', built));
return 0;
