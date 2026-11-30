# Isotope: rules for contributors and agents

Isotope is a build automation library for .NET 11 / C# 15. It is a from-scratch successor in spirit
to NUKE, designed to avoid what killed NUKE: a huge surface (99k lines of tool wrappers), reflection,
static state, exceptions as control flow, and a single maintainer.

## Hard rules

- **No reflection, no runtime code generation.** The library is `IsAotCompatible`; tests also run
  as a Native AOT binary in CI. A trim/AOT warning fails the build.
- **No mutable static state.** Pass context explicitly (`Params`, `CancellationToken`, ...).
- **Expected failures are values, not exceptions.** Use C# 15 `union` types. Exceptions are only
  for bugs; the Executor converts an exception thrown by a user action into a `Crashed` outcome,
  except an `OperationCanceledException` thrown once the run's token is cancelled, or an
  `AggregateException` holding only such exceptions (a blocking `.Wait()`, as `Executor.OnlyCancellations`
  defines it): that is `Cancelled`.
- **Unions stay flat.** A union nested in another does not convert implicitly (CS0029). Never expose
  or rely on `default(SomeUnion)`: its `Value` is null and a switch without a null arm throws
  `SwitchExpressionException` at runtime with no compiler warning.
- **Unions only when cases carry different data** and every caller must handle them all. Same data
  per case: use an `enum`.
- **No tool wrappers in the core.** Processes are started via `Sh.Run(tool, args)` with
  `ProcessStartInfo.ArgumentList`, never a command string.
- **Smallest scope that works.** Every new public member needs an issue that justifies it.

## Documentation ships with the feature

The documentation site lives in `docs/` and is published by GitHub Pages. A feature is not done
until its documentation is.

- **Same PR.** A change to public API or observable behaviour updates `docs/` in the same PR: the
  reference entry for every public type or member it adds or changes, and the getting-started
  example when a call shape changes. Keep the README example in sync too.
- **Samples compile.** Every C# snippet in `docs/` and `README.md` matches the current API. Copy
  it from a passing test or check it with `dotnet run` on a file-based app before committing.
  `scripts/check-doc-snippets.sh` builds every complete one (a `#:package`/`#:project` block, an
  html `Example` or `build.cs` block) with warnings as errors, and CI runs it. Other `csharp` and
  html `C#` blocks are fragments: counted, not built.
- **Plans include it.** Every implementation plan ends with a docs task (`docs:` scope or inside
  the feature commit) naming the pages it touches.
- **New pages carry the head tags.** A new `docs/` page copies the head of an existing one
  (canonical URL, Open Graph and Twitter tags, JSON-LD) with its own URL and description, and is
  added to `docs/sitemap.xml`.
- **Say so when there is nothing to document.** A PR with no user-visible change states
  `Docs: none (no public API or behaviour change)` in its description. Without that line or a
  `docs/` diff, the PR is not ready for review.

## Workflow

- TDD with TUnit: write the test, see it red for the right reason, then the minimal code.
- Test names: `Subject_condition_expected` (underscores allowed in tests only).
- Warnings are errors (`TreatWarningsAsErrors`, `AnalysisLevel=latest-recommended`).
- Before pushing: `dotnet run build.cs -- test test-aot` (restore, build, then the tests in JIT and
  as a Native AOT binary; CI runs the same targets plus `pack`). `build.cs` at the root is Isotope
  building itself: a friction met there becomes an issue, and any workaround it forces in
  `build.cs` names that issue in a comment.
- Single test class while iterating: `dotnet test -c Release --treenode-filter "/*/*/<TestClass>/*"`.
- Planner and Executor changes: add property-style tests (seeded random graphs) and check with
  Stryker.NET (MTP runner, preview) that no mutant survives unexplained: `dotnet tool restore`, then
  `dotnet stryker --config-file ../../stryker-config.json` from `tests/Isotope.Tests`.
  `.github/workflows/mutation.yml` runs the same every Monday and on demand
  (`gh workflow run mutation.yml`), fails under the `break` threshold and uploads the HTML report.
