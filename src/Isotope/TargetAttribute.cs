namespace Isotope;

/// <summary>
/// Makes a method of an <see cref="IsotopeBuild"/> class a target, named after the method in kebab case
/// (<c>CheckCoverage</c> is <c>check-coverage</c>).
/// </summary>
/// <remarks>
/// The method returns <see cref="Cmd"/>, <c>Cmd[]</c>, <see cref="Step"/> or <c>Task&lt;Step&gt;</c>, and takes
/// nothing or one <see cref="CancellationToken"/>. Any accessibility, static or not.
/// </remarks>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TargetAttribute : Attribute;
