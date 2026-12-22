#if !NET11_0_OR_GREATER
// The two types the C# 15 compiler needs to declare a `union`. .NET 11 has them, .NET 10 does not (ADR 0001).
// Internal: a build that targets net10.0 brings its own when it declares a union.
namespace System.Runtime.CompilerServices;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
internal sealed class UnionAttribute : Attribute;

internal interface IUnion
{
    object? Value { get; }
}
#endif
