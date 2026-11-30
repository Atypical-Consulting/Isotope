# Isotope: rules for contributors and agents

Isotope is a build automation library for .NET 11 / C# 15. It is a from-scratch successor in spirit
to NUKE, designed to avoid what killed NUKE: a huge surface (99k lines of tool wrappers), reflection,
static state, exceptions as control flow, and a single maintainer.

## Hard rules

- **No reflection, no runtime code generation.** The library is `IsAotCompatible`; tests also run
  as a Native AOT binary in CI. A trim/AOT warning fails the build.
- **No mutable static state.** Pass context explicitly (`Params`, `CancellationToken`, ...).
- **Expected failures are values, not exceptions.** Use C# 15 `union` types. Exceptions are only
  for bugs; the Executor converts an exception thrown by a user action into a `Crashed` outcome.
- **Unions stay flat.** A union nested in another does not convert implicitly (CS0029). Never expose
  or rely on `default(SomeUnion)`: its `Value` is null and a switch without a null arm throws
  `SwitchExpressionException` at runtime with no compiler warning.
- **Unions only when cases carry different data** and every caller must handle them all. Same data
  per case: use an `enum`.
- **No tool wrappers in the core.** Processes are started via `Sh.Run(tool, args)` with
  `ProcessStartInfo.ArgumentList`, never a command string.
- **Smallest scope that works.** Every new public member needs an issue that justifies it.

## Workflow

- TDD with TUnit: write the test, see it red for the right reason, then the minimal code.
- Test names: `Subject_condition_expected` (underscores allowed in tests only).
- Warnings are errors (`TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`).
- Before pushing: `dotnet build -c Release && dotnet test -c Release`.
- AOT check: `dotnet publish tests/Isotope.Tests -c Release -o artifacts/aot-tests && ./artifacts/aot-tests/Isotope.Tests`.
- Planner and Executor changes: add property-style tests (seeded random graphs) and check with
  Stryker.NET (MTP runner, preview) that no mutant survives unexplained.
