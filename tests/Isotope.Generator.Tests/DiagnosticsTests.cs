namespace Isotope.Generator.Tests;

public class DiagnosticsTests
{
    [Test]
    public async Task Valid_classes_report_nothing()
    {
        await Assert.That(GeneratorRun.Errors("""
            using Isotope;

            return await new GlobalBuild(args).Run();

            // Private, static, async, cancellable and keyword-named targets; a forward reference; two parts.
            partial class GlobalBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After(nameof(@class), nameof(GlobalBuild.Restore))]
                Cmd[] Pack() => [new("dotnet", "pack")];

                [Target]
                public static Cmd Restore() => new("dotnet", "restore");

                [Target, After([nameof(Restore)])]
                Step @class() => throw null!;

                [Target, After("Re" + "store", nameof(Restore))]
                async Task<Step> Push(CancellationToken ct) { await Task.Delay(1, ct); throw null!; }

                [Target]
                async Task Deploy(CancellationToken ct) => await Task.Delay(1, ct);

                [Target]
                static void Clean() { }
            }

            namespace @namespace.Inner
            {
                sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
                {
                    [Target, After(targets: ["Restore"])]
                    Cmd TestAot() => new("dotnet", "test");

                    [Target]
                    Cmd Restore() => new("dotnet", "restore");

                    [Target, After(new[] { nameof(Restore), nameof(TestAot) })]
                    Cmd _Under_score() => new("dotnet", "test");
                }

                // The compiler keeps only a partial method's attributes, wherever they are.
                partial class Split(string[] args) : IsotopeBuild(args)
                {
                    [Target] private partial Cmd One();
                    [After(nameof(Two))] private partial Cmd One() => new("dotnet");
                    [Target] Cmd Two() => new("dotnet");
                }
            }
            """,
            "partial class GlobalBuild { [Isotope.Target, Isotope.After(nameof(Pack))] Isotope.Cmd Last() => new(\"dotnet\"); }",
            // The halves of a partial method may be in two files.
            "using Isotope; partial class TwoFiles(string[] args) : IsotopeBuild(args) { [Target] private partial Cmd One(); [Target] Cmd Two() => new(\"dotnet\"); }",
            "using Isotope; partial class TwoFiles { [After(nameof(Two))] private partial Cmd One() => new(\"dotnet\"); }"))
            .IsEmpty();
    }

    // ---- ISO001: [After] names something that is not a target

    [Test]
    [Arguments("""{|ISO001:"Restor"|}""")]
    [Arguments("""{|ISO001:"restore"|}""")]
    [Arguments("{|ISO001:nameof(Helper)|}")]
    [Arguments("{|ISO001:nameof(Console)|}")]
    [Arguments("{|ISO001:nameof(Other.Restore)|}")]
    [Arguments("({|ISO001:nameof(Other.Restore)|})")]
    [Arguments("""{|ISO001:""|}""")]
    [Arguments("{|ISO001:null|}")]
    [Arguments("{|ISO001:default|}")]
    [Arguments("{|ISO001:(string)null!|}")]
    [Arguments("nameof(Restore), {|ISO001:null|}")]
    [Arguments("""{|ISO001:"A"|}, nameof(Restore), {|ISO001:"B"|}""")]
    [Arguments("""new[] { nameof(Restore), {|ISO001:"A"|} }""")]
    [Arguments("""new string[] { {|ISO001:"A"|} }""")]
    [Arguments("""[{|ISO001:"A"|}, nameof(Restore)]""")]
    [Arguments("""targets: {|ISO001:"A"|}""")]
    public async Task After_unknown_target_is_iso001(string arguments) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Restore() => new("dotnet");
            [Target, After({{arguments}})] Cmd Compile() => new("dotnet");
            void Helper() { }
        }
        class Other { public static void Restore() { } }
        """);

    [Test]
    [Arguments("{|ISO001:After|}")]
    [Arguments("{|ISO001:After()|}")]
    [Arguments("{|ISO001:After([])|}")]
    [Arguments("{|ISO001:After(new string[0])|}")]
    public async Task After_without_a_name_is_iso001(string attribute) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, {{attribute}}] Cmd Compile() => new("dotnet");
        }
        """);

    // The compiler already says what is wrong, at the same place.
    [Test]
    [Arguments("nameof({|CS0103:Restor|})")]
    [Arguments("{|CS1503:3|}")]
    [Arguments("{|CS0182:DateTime.Now.ToString()|}")]
    public async Task After_the_compiler_refuses_adds_no_error(string arguments) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After({{arguments}})] Cmd Compile() => new("dotnet");
        }
        """);

    [Test]
    public async Task Iso001_message_lists_the_targets()
    {
        await Assert.That(GeneratorRun.Message("""
            using Isotope;
            partial class MyBuild(string[] args) : IsotopeBuild(args)
            {
                [Target] Cmd Restore() => new("dotnet");
                [Target] Cmd Format() => new("dotnet");
                [Target, After("Restor")] Cmd Compile() => new("dotnet");
                [Target] Cmd Missing() => new("dotnet");
            }
            """)).IsEqualTo("'Restor' is not a [Target] method of 'MyBuild'; the other targets are: Restore, Format, Missing");
        await Assert.That(GeneratorRun.Message("""
            using Isotope;
            partial class MyBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After(null)] Cmd Compile() => new("dotnet");
            }
            """)).IsEqualTo("[After] names no target; write nameof with a [Target] method of 'MyBuild', or remove [After]");
    }

    // ---- ISO002: a loop

    [Test]
    [Arguments("{|ISO002:nameof(Compile)|}")]
    [Arguments("""nameof(Restore), {|ISO002:"Compile"|}""")]
    public async Task Self_cycle_is_iso002(string arguments) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Restore() => new("dotnet");
            [Target, After({{arguments}})] Cmd Compile() => new("dotnet");
        }
        """);

    [Test]
    public async Task Cycle_is_iso002() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After(nameof(Compile))] Cmd Pack() => new("dotnet");
            [Target, After(nameof(Test))] Cmd Compile() => new("dotnet");
            [Target, After(nameof(Format), {|ISO002:nameof(Compile)|})] Cmd Test() => new("dotnet");
            [Target] Cmd Format() => new("dotnet");
        }
        """);

    [Test]
    public async Task Each_cycle_is_reported() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After(nameof(B))] Cmd A() => new("dotnet");
            [Target, After({|ISO002:nameof(A)|})] Cmd B() => new("dotnet");
            [Target, After(nameof(D))] Cmd C() => new("dotnet");
            [Target, After({|ISO002:nameof(C)|})] Cmd D() => new("dotnet");
        }
        """);

    // The name Compile is one mistake, the loop another: both are reported at once.
    [Test]
    public async Task Cycle_through_an_overload_is_iso002() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
            [Target, After(nameof(Test))] Cmd {|ISO004:Compile|}(CancellationToken ct) => new("dotnet");
            [Target, After({|ISO002:nameof(Compile)|})] Cmd Test() => new("dotnet");
        }
        """);

    [Test]
    public async Task Iso002_message_shows_the_loop() => await Assert.That(GeneratorRun.Message("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After(nameof(Compile))] Cmd Pack() => new("dotnet");
            [Target, After(nameof(Test))] Cmd Compile() => new("dotnet");
            [Target, After(nameof(Compile))] Cmd Test() => new("dotnet");
        }
        """)).IsEqualTo("Targets wait for each other: Compile -> Test -> Compile; remove one of these [After] names");

    [Test]
    public async Task RunsAfter_unknown_target_is_iso001() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, RunsAfter({|ISO001:"Clen"|})] Cmd Restore() => new("dotnet");
            [Target] Cmd Clean() => new("dotnet");
        }
        """);

    [Test]
    public async Task RunsAfter_without_a_name_is_iso001() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, {|ISO001:RunsAfter|}] Cmd Restore() => new("dotnet");
        }
        """);

    [Test]
    public async Task Loop_through_RunsAfter_is_iso002() => await Assert.That(GeneratorRun.Message("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After(nameof(Clean))] Cmd Restore() => new("dotnet");
            [Target, RunsAfter(nameof(Restore))] Cmd Clean() => new("dotnet");
        }
        """)).IsEqualTo("Targets wait for each other: Restore -> Clean -> Restore; remove one of these [RunsAfter] names");

    [Test]
    public async Task RunsAfter_without_Target_is_iso003() => await Assert.That(GeneratorRun.Message("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Clean() => new("dotnet");
            [RunsAfter(nameof(Clean))] Cmd Restore() => new("dotnet");
        }
        """)).IsEqualTo("'Restore' has [RunsAfter] but is not a target; add [Target], or remove [RunsAfter]");

    // ---- ISO003: a method that cannot be a target

    [Test]
    [Arguments("int {|ISO003:Bad|}() => 1;")]
    [Arguments("string {|ISO003:Bad|}() => null!;")]
    [Arguments("Cmd? {|ISO003:Bad|}() => null;")]
    [Arguments("Task<Cmd> {|ISO003:Bad|}() => null!;")]
    [Arguments("ValueTask<Step> {|ISO003:Bad|}() => throw null!;")]
    [Arguments("System.Collections.Generic.List<Cmd> {|ISO003:Bad|}() => null!;")]
    [Arguments("Cmd[,] {|ISO003:Bad|}() => null!;")]
    [Arguments("Other.Cmd {|ISO003:Bad|}() => null!;")]
    [Arguments("async void {|ISO003:Bad|}() { await Task.Yield(); }")]
    [Arguments("Task<int> {|ISO003:Bad|}() => null!;")]
    [Arguments("Cmd {|ISO003:Bad|}(string text) => new(text);")]
    [Arguments("Cmd {|ISO003:Bad|}(CancellationToken ct, int more) => new(\"dotnet\");")]
    [Arguments("Cmd {|ISO003:Bad|}(CancellationToken? ct) => new(\"dotnet\");")]
    [Arguments("Cmd {|ISO003:Bad|}(ref CancellationToken ct) => new(\"dotnet\");")]
    [Arguments("Cmd {|ISO003:Bad|}(params CancellationToken[] ct) => new(\"dotnet\");")]
    [Arguments("Cmd {|ISO003:Bad|}(__arglist) => new(\"dotnet\");")]
    [Arguments("Cmd {|ISO003:Bad|}<T>() => new(\"dotnet\");")]
    [Arguments("ref Cmd {|ISO003:Bad|}() => throw null!;")]
    public async Task Wrong_shape_is_iso003(string method) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] {{method}}
            [Target] Cmd Good(CancellationToken ct = default) => new("dotnet");
        }
        namespace Other { class Cmd; }
        """);

    [Test]
    [Arguments("[Target] Cmd IOther.{|ISO003:Bad|}() => null!;")]
    [Arguments("int Bad { [{|ISO003:Target|}] get => 0; }")]
    [Arguments("[{|ISO003:Target|}] public static MyBuild operator +(MyBuild one) => one;")]
    [Arguments("[{|ISO003:Target|}] ~MyBuild() { }")]
    [Arguments("[{|CS0592:Target|}] MyBuild() : this([]) { }")]
    [Arguments("void Outer() { [After(\"Good\")] Cmd {|ISO003:Bad|}() => null!; Bad(); }")]
    [Arguments("void Outer() { [Target] Cmd {|ISO003:Bad|}() => null!; Bad(); }")]
    [Arguments("Func<Cmd> bad = [{|ISO003:Target|}] () => null!;")]
    public async Task Not_an_ordinary_method_is_iso003(string member) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args), IOther
        {
            public Cmd Bad2() => null!;
            {{member}}
            [Target] Cmd Good() => new("dotnet");
        }
        interface IOther { Cmd Bad() => null!; }
        """);

    [Test]
    public async Task Target_outside_a_class_is_iso003() => await GeneratorRun.Reports("""
        using Isotope;
        Compile();
        Func<Cmd> lambda = [{|ISO003:Target|}] () => null!;
        [Target] Cmd {|ISO003:Compile|}() => new("dotnet");
        """);

    [Test]
    public async Task After_without_target_is_iso003() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Restore() => new("dotnet");
            [After(nameof(Restore))] Cmd {|ISO003:Compile|}() => new("dotnet");
            [Target, After(nameof(Compile))] Cmd Test() => new("dotnet");
        }
        """);

    [Test]
    public async Task After_in_a_class_without_targets_is_iso003() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [After({|ISO001:"Nothing"|})] Cmd {|ISO003:Compile|}() => new("dotnet");
        }
        """);

    // The compiler already says what is wrong.
    [Test]
    [Arguments("{|CS0246:Cmmd|} Bad() => null!;")]
    [Arguments("{|CS0246:Cmmd|}[] Bad() => null!;")]
    [Arguments("Task<{|CS0246:Stp|}> Bad() => null!;")]
    [Arguments("Cmd Bad({|CS0246:CancelationToken|}? ct) => null!;")]
    [Arguments("Cmd Bad({|CS0246:CancelationToken|} ct) => null!;")]
    public async Task Unknown_type_adds_no_error(string method) => await GeneratorRun.Reports($$"""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] {{method}}
        }
        """);

    [Test]
    [Arguments("[Target] int Bad() => 1;", "'Bad' cannot be a target: it returns 'int'; return Cmd, Cmd[], Step, Task<Step>, Task or void")]
    [Arguments("[Target] Cmd? Bad() => null;", "'Bad' cannot be a target: it returns 'Isotope.Cmd?'; return Cmd, Cmd[], Step, Task<Step>, Task or void")]
    [Arguments("[Target] async void Bad() => await Task.Yield();", "'Bad' cannot be a target: it is async void, so its failure would end the process; return Task")]
    [Arguments("[Target] Cmd Bad(int x) => null!;", "'Bad' cannot be a target: its parameters are not allowed; take nothing or one CancellationToken")]
    [Arguments("[Target] Cmd Bad<T>() => null!;", "'Bad' cannot be a target: it is generic; remove its type parameters")]
    [Arguments("[Target] Cmd Good() => null!; [After(nameof(Good))] Cmd Bad() => null!;", "'Bad' has [After] but is not a target; add [Target], or remove [After]")]
    [Arguments("int Bad { [Target] get => 0; }", "[Target] cannot be used here; write the target as a method of the build class")]
    public async Task Iso003_message_says_what_to_do(string members, string message) =>
        await Assert.That(GeneratorRun.Message($"using Isotope; partial class MyBuild(string[] args) : IsotopeBuild(args) {{ {members} }}")).IsEqualTo(message);

    // ---- ISO004: one name, two targets

    [Test]
    public async Task Overload_is_iso004() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
            [Target] Cmd {|ISO004:Compile|}(CancellationToken ct) => new("dotnet");
            [Target, After(nameof(Compile))] Cmd Test() => new("dotnet");
            Cmd Test(string notATarget) => new(notATarget);
        }
        """);

    [Test]
    public async Task Same_kebab_name_is_iso004() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd TestAot() => new("dotnet");
            [Target] Cmd {|ISO004:TestAOT|}() => new("dotnet");
            [Target] Cmd {|ISO004:testAot|}() => new("dotnet");
        }
        """);

    [Test]
    [Arguments("[Target] Cmd TestAot() => null!; [Target] Cmd TestAOT() => null!;", "'TestAOT' and 'TestAot' are both the target 'test-aot'; rename one of them")]
    [Arguments("[Target] Cmd Test() => null!; [Target] Cmd Test(CancellationToken ct) => null!;", "'Test' is already a target; give this method another name")]
    public async Task Iso004_message_says_what_to_do(string members, string message) =>
        await Assert.That(GeneratorRun.Message($"using Isotope; partial class MyBuild(string[] args) : IsotopeBuild(args) {{ {members} }}")).IsEqualTo(message);

    // ---- ISO005: a class that cannot be a build

    // Not CS0534: the compiler asks for `partial` too, at the same place.
    [Test]
    public async Task Non_partial_class_is_iso005() => await GeneratorRun.Reports("""
        using Isotope;
        class {|CS0260:{|ISO005:MyBuild|}|}(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
            [Target] Cmd Restore() => new("dotnet");
        }
        """);

    [Test]
    [Arguments("partial class Outer { partial class {|ISO005:MyBuild|}(string[] args) : IsotopeBuild(args) { $ } }")]
    [Arguments("partial struct Outer<T> { partial interface I<U> { partial class {|ISO005:MyBuild|}(string[] args) : IsotopeBuild(args) { $ } } }")]
    [Arguments("class Outer { partial class {|CS0534:{|ISO005:MyBuild|}|}(string[] args) : IsotopeBuild(args) { $ } }")]
    [Arguments("partial class {|ISO005:MyBuild|}<T>(string[] args) : IsotopeBuild(args) where T : class { $ }")]
    [Arguments("abstract partial class {|ISO005:MyBuild|}(string[] args) : IsotopeBuild(args) { $ }")]
    [Arguments("file partial class {|CS0534:{|ISO005:MyBuild|}|}(string[] args) : IsotopeBuild(args) { $ }")]
    public async Task Nested_generic_or_abstract_class_is_iso005(string text) => await GeneratorRun.Reports(
        "using Isotope;\n" + text.Replace("$", "[Target] Cmd Compile() => new(\"dotnet\");", StringComparison.Ordinal));

    [Test]
    [Arguments("partial class {|ISO005:MyBuild|} { $ }")]
    [Arguments("class {|ISO005:MyBuild|} { $ }")]
    [Arguments("static class {|ISO005:MyBuild|} { [Target] static Cmd Compile() => null!; }")]
    [Arguments("partial struct {|ISO005:MyBuild|} { $ }")]
    [Arguments("partial interface {|ISO005:MyBuild|} { $ }")]
    [Arguments("partial record {|ISO005:MyBuild|} { $ }")]
    [Arguments("static class {|ISO005:MyBuild|} { extension(string text) { $ } }")]
    [Arguments("abstract class Base(string[] args) : IsotopeBuild(args); partial class {|ISO005:MyBuild|}(string[] args) : Base(args) { $ }")]
    public async Task Class_not_deriving_from_isotopebuild_is_iso005(string text) => await GeneratorRun.Reports(
        "using Isotope;\n" + text.Replace("$", "[Target] Cmd Compile() => new(\"dotnet\");", StringComparison.Ordinal));

    [Test]
    public async Task Class_deriving_from_a_build_class_is_iso005() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
        }
        partial class {|ISO005:Nightly|}(string[] args) : MyBuild(args)
        {
            [Target] Cmd Extra() => new("dotnet");
        }
        """);

    [Test]
    public async Task Class_deriving_from_a_generic_build_class_adds_no_error() => await GeneratorRun.Reports("""
        using Isotope;
        partial class {|ISO005:MyBuild|}<T>(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
        }
        partial class {|ISO005:Nightly|}(string[] args) : MyBuild<int>(args)
        {
            [Target] Cmd Extra() => new("dotnet");
        }
        """);

    [Test]
    public async Task Class_without_targets_deriving_from_an_abstract_one_adds_no_error() => await GeneratorRun.Reports("""
        using Isotope;
        abstract partial class {|ISO005:Common|}(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
        }
        class MyBuild(string[] args) : Common(args);
        """);

    // Its targets would be those of the base class, so the base class is sealed.
    [Test]
    public async Task Build_class_cannot_be_derived_from() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target] Cmd Compile() => new("dotnet");
        }
        class Nightly(string[] args) : {|CS0509:MyBuild|}{|CS1729:(args)|};
        """);

    // Two files, one name each: they are two classes, not two halves of one.
    [Test]
    [Arguments("file partial class MyBuild(string[] args) : IsotopeBuild(args) { $ }", 2)]
    [Arguments("file partial class Outer { partial class MyBuild(string[] args) : IsotopeBuild(args) { $ } }", 2)]
    public async Task File_local_classes_are_not_mixed(string text, int classes)
    {
        var source = "using Isotope; " + text.Replace("$", "[Target] Cmd Test() => new(\"dotnet\");", StringComparison.Ordinal);
        var errors = GeneratorRun.Errors(source, source).Where(error => error.Id.StartsWith("ISO", StringComparison.Ordinal)).ToList();

        await Assert.That(errors.Count).IsEqualTo(classes);
        await Assert.That(errors.All(error => error.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("must not be file-local", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Hand_written_declare_gets_no_second_one() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After({|ISO001:"Restor"|})] Cmd Compile() => new("dotnet");
            protected override System.Collections.Generic.IReadOnlyList<Target> Declare() => [];
        }
        """);

    // The compiler already says what is wrong.
    [Test]
    public async Task Unknown_base_class_adds_no_error() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : {|CS0246:IsotopeBuid|}{|CS1729:(args)|}
        {
            [Target] Cmd Compile() => new("dotnet");
        }
        """);

    [Test]
    [Arguments("partial class Outer { partial class MyBuild<T>(string[] args) : IsotopeBuild(args) { $ } }", "Build class 'MyBuild' must not be nested; must not be generic")]
    [Arguments("partial struct MyBuild { $ }", "Build class 'MyBuild' must be a class; must derive directly from IsotopeBuild")]
    [Arguments("class MyBuild { $ }", "Build class 'MyBuild' must be partial; must derive directly from IsotopeBuild")]
    [Arguments("abstract partial class MyBuild(string[] args) : IsotopeBuild(args) { $ }", "Build class 'MyBuild' must not be abstract")]
    public async Task Iso005_message_says_what_to_do(string text, string message) =>
        await Assert.That(GeneratorRun.Message("using Isotope; " + text.Replace("$", "[Target] Cmd Compile() => new(\"dotnet\");", StringComparison.Ordinal))).IsEqualTo(message);

    // ---- together

    [Test]
    public async Task Several_mistakes_are_all_reported() => await GeneratorRun.Reports("""
        using Isotope;
        partial class MyBuild(string[] args) : IsotopeBuild(args)
        {
            [Target, After({|ISO001:"Restor"|})] Cmd Compile() => new("dotnet");
            [Target, After({|ISO002:nameof(Test)|})] int {|ISO003:Test|}() => 1;
            [Target] Cmd {|ISO004:compile|}() => new("dotnet");
            [After(nameof(Test))] Cmd {|ISO003:Pack|}(string text) => new(text);
        }
        partial class {|ISO005:Other|} { [Target, After({|ISO001:null|})] int {|ISO003:Test|}() => 1; }
        partial class Fine(string[] args) : IsotopeBuild(args) { [Target] Cmd Test() => new("dotnet"); }
        """);

    [Test]
    public async Task Every_error_has_a_help_link_to_its_section()
    {
        var errors = GeneratorRun.Errors("""
            using Isotope;
            partial class MyBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After("Restor", nameof(Compile))] Cmd Compile() => new("dotnet");
                [Target] int compile() => 1;
            }
            abstract partial class Other(string[] args) : IsotopeBuild(args) { [Target] Cmd Test() => new("dotnet"); }
            """);

        await Assert.That(errors.Select(error => error.Id).Order()).IsEquivalentTo(["ISO001", "ISO002", "ISO003", "ISO004", "ISO005"]);
        foreach (var error in errors)
        {
            await Assert.That(error.Descriptor.HelpLinkUri).IsEqualTo($"https://atypical-consulting.github.io/Isotope/api.html#{error.Id.ToLowerInvariant()}");
        }
    }

    // Else the build would compile, with no target at all.
    [Test]
    public async Task Errors_cannot_be_turned_off()
    {
        var compilation = GeneratorRun.Compile("""
            using Isotope;
            partial class MyBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After("Restor")] Cmd Compile() => new("dotnet");
            }
            """);
        compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions([new("ISO001", Microsoft.CodeAnalysis.ReportDiagnostic.Suppress)]));
        GeneratorRun.Driver().RunGeneratorsAndUpdateCompilation(compilation, out _, out var reported);

        await Assert.That(reported.Select(diagnostic => diagnostic.Id)).IsEquivalentTo(["ISO001"]);
    }

    // One build class per prefix of a valid source: what the generator sees while the user types.
    [Test]
    public async Task Unfinished_source_never_throws()
    {
        const string source = """
            using Isotope;
            namespace N;
            partial class MyBuild(string[] args) : IsotopeBuild(args)
            {
                [Target, After(nameof(Test), "Restore")] Cmd[] Compile(CancellationToken ct) => [new("dotnet")];
                [After(new[] { nameof(Restore), "Restore" })] [Target] Task<Step> Test() => throw null!;
                [Target] Cmd Restore() => new("dotnet");
            }
            """;
        for (var length = 0; length <= source.Length; length++)
        {
            await Assert.That(GeneratorRun.Errors(source[..length]).Any(error => error.Id == "CS8785")).IsFalse();
        }
    }
}
