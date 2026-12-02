#pragma warning disable CA1822 // a target is an instance method by default, as a user writes it
#pragma warning disable CA1050 // a build.cs class has no namespace

using Isotope;

sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
{
    [Target]
    Step One() => new Ok();
}

// The targets of a partial class may be spread over several parts.
sealed partial class GlobalBuild
{
    [Target, Isotope.After(nameof(One))] // TUnit has an After too, and outside namespace Isotope neither wins
    Step Two() => new Ok();
}

namespace Isotope.Tests.Other
{
    sealed partial class OtherBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        Step Elsewhere() => new Ok();
    }

    // Every way to write the names of [After].
    sealed partial class AfterBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        Step A() => new Ok();

        [Target]
        Step B() => new Ok();

        [Target, Isotope.After(nameof(AfterBuild.A), "B")]
        Step Plain() => new Ok();

        [Target, Isotope.After("" + "A", (nameof(B)))]
        Step Expression() => new Ok();

        [Target, Isotope.After([nameof(A), nameof(B)])]
        Step Collection() => new Ok();

        [Target, Isotope.After(new[] { nameof(A), nameof(B) })]
        Step Array() => new Ok();

        [Target, Isotope.After(targets: [nameof(A), nameof(B)])]
        Step Named() => new Ok();

        [Target, Isotope.After(nameof(A), nameof(B), nameof(A))]
        Step Repeated() => new Ok();
    }

    sealed partial class GlobalBuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        Step Three() => new Ok();
    }

    sealed partial class Globalbuild(string[] args) : IsotopeBuild(args)
    {
        [Target]
        Step Four() => new Ok();
    }
}
