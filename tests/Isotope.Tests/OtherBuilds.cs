#pragma warning disable CA1822 // a target is an instance method by default, as a user writes it
#pragma warning disable CA1050 // a build.cs class has no namespace

using Isotope;

internal sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    private Step One() => new Ok();
}

// The targets of a partial class may be spread over several parts.
internal sealed partial class GlobalBuild
{
    [Target, Isotope.After(nameof(One))] // TUnit has an After too, and outside namespace Isotope neither wins
    private Step Two() => new Ok();
}

namespace Isotope.Tests.Other
{
    internal sealed partial class OtherBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        private Step Elsewhere() => new Ok();
    }

    // Every way to write the names of [After].
    internal sealed partial class AfterBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        private Step A() => new Ok();

        [Target]
        private Step B() => new Ok();

        [Target, Isotope.After(nameof(AfterBuild.A), "B")]
        private Step Plain() => new Ok();

        [Target, Isotope.After("" + "A", (nameof(B)))]
        private Step Expression() => new Ok();

        [Target, Isotope.After([nameof(A), nameof(B)])]
        private Step Collection() => new Ok();

        [Target, Isotope.After(new[] { nameof(A), nameof(B) })]
        private Step Array() => new Ok();

        [Target, Isotope.After(targets: [nameof(A), nameof(B)])]
        private Step Named() => new Ok();

        [Target, Isotope.After(nameof(A), nameof(B), nameof(A))]
        private Step Repeated() => new Ok();
    }

    internal sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        private Step Three() => new Ok();
    }

    internal sealed partial class Globalbuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        private Step Four() => new Ok();
    }
}
