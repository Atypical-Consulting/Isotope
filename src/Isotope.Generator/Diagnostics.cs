using Microsoft.CodeAnalysis;

namespace Isotope.Generator;

/// <summary>The mistakes the generator reports, each with a section in docs/api.html.</summary>
internal static class Diagnostics
{
    public static readonly DiagnosticDescriptor UnknownTarget = Error("ISO001", "[After] does not name a target");
    public static readonly DiagnosticDescriptor Loop = Error("ISO002", "Targets wait for each other");
    public static readonly DiagnosticDescriptor WrongMethod = Error("ISO003", "The method cannot be a target");
    public static readonly DiagnosticDescriptor SameName = Error("ISO004", "Two targets have the same name");
    public static readonly DiagnosticDescriptor WrongClass = Error("ISO005", "The class cannot be a build");

    // The whole message is written where the mistake is found. Not configurable: with NoWarn, the class
    // would compile with the empty Declare() it gets, so with no target at all.
    private static DiagnosticDescriptor Error(string id, string title) => new(
        id, title, "{0}", "Isotope", DiagnosticSeverity.Error, isEnabledByDefault: true,
        helpLinkUri: "https://atypical-consulting.github.io/Isotope/api.html#" + id.ToLowerInvariant(),
        customTags: WellKnownDiagnosticTags.NotConfigurable);
}
