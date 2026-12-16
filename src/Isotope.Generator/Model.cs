using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

// Only plain values with value equality travel through the generator's pipeline, never symbols, syntax or
// a Location (which holds a syntax tree): that is what lets Roslyn reuse its output.
namespace Isotope.Generator
{
    /// <summary>A list equal to another with the same items (ImmutableArray compares by reference).</summary>
    internal readonly struct Values<T>(ImmutableArray<T> items) : IEquatable<Values<T>>
    {
        public ImmutableArray<T> Items => items.IsDefault ? ImmutableArray<T>.Empty : items;
        public bool Equals(Values<T> other) => Items.SequenceEqual(other.Items);
        public override bool Equals(object? obj) => obj is Values<T> other && Equals(other);
        public override int GetHashCode() => Items.Length;
    }

    /// <summary>A place in the source, to turn back into a Location when it is reported.</summary>
    internal sealed record Place(string Path, TextSpan Span, LinePositionSpan Lines)
    {
        public static Place Of(SyntaxNodeOrToken syntax) =>
            new(syntax.SyntaxTree!.FilePath, syntax.Span, syntax.GetLocation()!.GetLineSpan().Span);

        public Location ToLocation() => Location.Create(Path, Span, Lines);
    }

    /// <summary>A mistake to report.</summary>
    internal sealed record Problem(DiagnosticDescriptor Rule, Place Place, string Message);

    /// <summary>A name in [After], or in [RunsAfter] when <paramref name="OrderOnly"/>.</summary>
    internal sealed record Dependency(string Name, Place Place, bool OrderOnly = false);

    /// <summary>The type that holds a target.</summary>
    /// <param name="Key">Tells two types apart.</param>
    /// <param name="BaseKey">The key of its base class.</param>
    /// <param name="Namespace">Empty for the global namespace.</param>
    /// <param name="Name">Its short name.</param>
    /// <param name="Header">One line per type to open before the generated method, or null when nothing can be added to it.</param>
    /// <param name="IsAbstract">True when it cannot be sealed.</param>
    /// <param name="NeedsDeclare">True when the compiler would report CS0534, on it or on a class deriving from it, without a Declare().</param>
    /// <param name="Wrong">Why it cannot be a build (ISO005), or null.</param>
    /// <param name="Refused">True when the compiler itself reports an error on its base class.</param>
    internal sealed record BuildClass(string Key, string? BaseKey, string Namespace, string Name, string? Header, bool IsAbstract, bool NeedsDeclare, Problem? Wrong, bool Refused);

    /// <summary>A method with [Target], or with [After] only.</summary>
    /// <param name="Class">Null outside any type.</param>
    /// <param name="Name">Null when it is not an ordinary method, so cannot be named.</param>
    /// <param name="Place">Where its name is.</param>
    /// <param name="IsTarget">False when it has only [After].</param>
    /// <param name="Call">The Task&lt;Step&gt; expression of the target's lambda, or null when it cannot be called.</param>
    /// <param name="After">The names it must run after: its dependencies, and the targets it only waits for.</param>
    /// <param name="Problems">What is wrong with the method alone.</param>
    /// <param name="Refused">True when the compiler itself reports an error on an attribute or a type.</param>
    internal sealed record Method(
        BuildClass? Class, string? Name, Place Place, bool IsTarget, string? Call, Values<Dependency> After, Values<Problem> Problems, bool Refused);

    /// <summary>What one build class adds to the compilation: a file, problems, or both.</summary>
    internal sealed record Output(string File, string? Source, Values<Problem> Problems);
}

namespace System.Runtime.CompilerServices
{
    // Records need it, and netstandard2.0 does not have it.
    internal static class IsExternalInit;
}
