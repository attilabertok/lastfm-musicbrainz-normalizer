# Development conventions

These conventions apply to contributors and coding agents. They adapt established C# development practices to a local-first CLI; they do not imply that the bootstrap implementation or its tooling has already been verified.

## Design and delivery

- Use TDD and Specification by Example: agree observable behavior, write a failing test, implement, then refactor. Keep domain boundaries and terminology explicit.
- Prefer cohesive modules and pure domain rules. Keep domain/application independent of concrete persistence, HTTP and logging providers. Use explicit Result/Option-like outcomes for expected failures when useful; do not invent abstractions solely for uniformity.
- Evaluate maintained libraries before building common infrastructure. Introduce dependencies only for a clear benefit; consider license, compatibility, maintenance and testability.
- Deliver bounded, reviewable changes. Preserve unrelated work, record exceptions and blockers, update the feature ledger with acceptance evidence. For substantial design work write a linked design and implementation plan before implementation.
- Use temporary feature flags when needed to preserve existing behavior. Register a named uppercase snake-case flag, default off, document owner/purpose/removal criterion; read startup configuration consistently and gate actions before side effects. Test old and new paths; retire the flag, old path and opt-in instructions together after acceptance. Never gate validation, safe migrations, privacy, rate limiting or other mandatory safeguards. Avoid adding a flag framework until useful.

## Project and build organization

Keep production code under `src/` and tests under `tests/` (the existing fixture directory). Create projects only for real boundaries. Shared reusable test support belongs in a test-only library. Use bug/task IDs in filenames under docs/bugs and docs/tasks.

Target net11.0 for C# projects; document SDK and upgrade decisions separately. During milestone 1 configure central NuGet package versions in `Directory.Packages.props`, shared build settings in `Directory.Build.props`, StyleCop analyzers and the supplied editor/style rules. Prefer root bin/<ProjectName> and obj/<ProjectName> outputs with cross-platform paths; exclude stale nested generated artifacts from compilation, and verify this with a regression check. Keep generated output out of commits. Use nullable reference types, async/cancellation where appropriate, and portable paths. Verify restore, build and test commands on the supported environment and document them in README. Do not claim a solution file or command exists before it is implemented.

## Coding style and naming

- Four spaces, file-scoped namespaces, PascalCase types/members, camelCase parameters/locals, using directives outside namespaces, final newline. Prefer one top-level type per file.
- Every abstract class and abstract record name ends in Base.
- Follow .editorconfig and stylecop.json. Enable analyzers during bootstrap, confirm a clean build and do not suppress diagnostics without a documented reason.

### Parameters and public contracts

- More than three parameters triggers review, not automatic failure. Look for data clumps, primitive obsession and missing value objects or command/query concepts. Keep intentionally explicit signatures when justified; do not introduce a parameter object merely to reduce a count.
- Put reasonable defaults last. Use optional cancellation as `CancellationToken cancellationToken = default`, last. Pass tokens through async boundaries.
- When accepting a typed logger, use `ILogger<T>? logger = null` with `NullLogger<T>.Instance` fallback; put it before cancellation if both occur. Do not introduce a logging dependency into pure domain rules.
- No boolean control parameters on methods or constructors. Prefer a named enum, command or options/value object that makes call-site intent clear. Boolean domain data is fine. For required external/framework signatures, document compatibility exceptions.
- For public/interface changes consider all implementations, callers, mocks, adapters and compatibility. Plan refactors in bounded behavior-preserving slices with regression tests.

## Semantic logging

Use Microsoft.Extensions.Logging abstractions at infrastructure/composition boundaries; choose a concrete provider only when needed. When port inputs and results contain the needed information, prefer a DI logging decorator. For internal transitions put logger state, event definitions, scopes, timers and classification helpers in X.Logging.cs partials, calling named helpers at transitions. Prefer source-generated LoggerMessage methods with constant English templates, stable event IDs and named structured properties.

Report durable success only after the outcome occurs; distinguish cancellation, expected rejection and unexpected failure. Log unexpected exceptions once at the translating boundary and preserve the original exception internally. Do not alter Result semantics to accommodate logging. Use correlation scopes and reviewed scalar metadata; do not log raw event data, artist/track/album titles, personal paths, credentials, raw HTTP response payloads or arbitrary exception messages to shared sinks. Sanitize exception snapshots and scope values before external transport. Keep event catalogs and redaction tests if external diagnostic sinks are introduced. No Seq dependency is required; external telemetry is opt-in. Diagnostic logging is not the durable audit trail.

## Testing

Use **TUnit** for all new runnable test projects, built on Microsoft.Testing.Platform (MTP). Do not use xUnit/NUnit runners or legacy VSTest packages. Pin the .NET 11-compatible TUnit version in `Directory.Packages.props` and verify package restore, source-generated discovery and CI execution. Reference the TUnit meta-package in runnable test projects; use TUnit.Core in test support libraries if runner wiring is not needed. Prefer native TUnit assertions and await every assertion. Reusable domain-specific assertions are encouraged when they express a real shared concept. Do not add FluentAssertions solely to reproduce a previous framework's style.

### Taxonomy

| Level | Boundary |
| --- | --- |
| Unit | Logic isolated from filesystem, database, HTTP, environment and other real infrastructure; Infrastructure policies with test doubles can be unit tests. |
| Component | Real SQLite, filesystem/ZIP, DI composition or multiple cooperating classes; fake HTTP handlers for network boundaries. |
| Acceptance | Feature-oriented flow through the CLI and multiple application boundaries, using synthetic data and fake services. |

Use a 1:N relationship between production projects and runnable test projects: for each production project, create `<ProductionProject>.Tests.<Level>` for each test type actually present. Use `.Tests.Unit`, `.Tests.Component` (integration), and `.Tests.Acceptance` (functional/acceptance) as the canonical names in this repository; do not create empty projects or separate synonymous levels. For example, `LastFmNormalizer.Core` may have `LastFmNormalizer.Core.Tests.Unit` and `LastFmNormalizer.Core.Tests.Component` when both boundaries are exercised. Cross-project functional/acceptance flows belong to the production entry point (e.g. the CLI); the owning test project may reference other production projects as necessary. Shared test-only support libraries are not runnable suites. Supply one consistent category per runnable project (or equivalent verified assembly-level metadata); shared fixtures stay test-only. Split mixed-level fixtures by test boundary. No default live HTTP, shared production database or private data. Use isolated temporary files/databases, deterministic clock, controlled HTTP responses, and independent state. TUnit executes tests concurrently: isolate each case and restrict parallelism only where a genuine shared resource requires it.

### Unit fixture structure and naming

Keep subject fixture in `SubjectTests.cs` as a public partial class with common setup. Group tests by production member in a public sealed nested class deriving directly from the outer fixture in `SubjectTests.Member.cs`. Constructors use Constructor; property groups may name accessors. Put attributed tests only in concrete member groups, not on the outer fixture, to avoid duplicate discovery. Verify this structure with TUnit in M1 before applying it throughout; if the runner has a discovery limitation, document the evidence and agree a minimal alternative rather than silently losing cases.

Test method names follow `Should_ExpectedAction[_When_InitialCondition]`, using PascalCase in each segment and no extra underscores. Name component and acceptance tests by observable behavior and group by component or feature. Example of the proposed TUnit member layout (illustrative, not a verified test):

```csharp
// DurationTests.cs
public partial class DurationTests
{
    // Common setup and helpers, no attributed test methods.
}

// DurationTests.Calculate.cs
public partial class DurationTests
{
    public sealed class Calculate : DurationTests
    {
        [Test]
        public async Task Should_ReturnZero_When_CollectionIsEmpty()
        {
            await Assert.That(Array.Empty<int>().Sum()).IsEqualTo(0);
        }
    }
}
```

The example shows structure only, not a production behavior test. Use Arrange/Act/Assert when it improves readability.

### Fixtures and generated data

Use explicit hand-authored examples for protocol boundaries, matching ambiguity, durations, release dates, failure modes and acceptance scenarios. Prefer Bogus for arbitrary realistic test data and AutoFixture for injecting or constructing SUTs, dependencies and test data objects. Use fixture customizations to compose Bogus-generated objects with AutoFixture where beneficial. These are defaults rather than mandatory ceremony: keep behavior-relevant values explicit and retain simpler setup where justified. Seed or otherwise control generated inputs and report seeds on failures where relevant. Evaluate compatibility with TUnit data sources in a small pure and a dependency-injected test before adopting an integration package; do not import xUnit AutoData/InlineAutoData attributes. Prefer TUnit Arguments, MethodDataSource and ClassDataSource when appropriate; do not hide meaningful setup or obscure failures. Record compatibility and package decisions centrally. Consider AutoFixture conventions/idioms only if a maintained compatible package offers a demonstrable benefit.

### Running and verification

Consult official TUnit [installation](https://tunit.dev/docs/getting-started/installation/), [running tests](https://tunit.dev/docs/getting-started/running-your-tests/), [filters](https://tunit.dev/docs/execution/test-filters/) and [data sources](https://tunit.dev/docs/writing-tests/data-driven-overview/). Use `dotnet run --project <test-project> -- --report-trx` as an initial project-level runner, and `--treenode-filter` for focused cases. On the initially targeted SDK verify solution-level dotnet test integration and argument forwarding before documenting a canonical command. Use MTP coverage/TRX reporting when needed; avoid VSTest-specific Microsoft.NET.Test.Sdk and Coverlet packages. Fail validation on zero unexpectedly discovered tests. Record discovered, passed, failed and skipped cases, focused and broader runs, build/analyzer results and actual SDK. No numeric coverage threshold; protect behavior with relevant regression and acceptance tests.

## Verification and release

Run focused tests during each slice, then relevant full suites before completion. Preserve test discovery and assertions when refactoring tests. Document SDK, commands, results, limitations and migration implications. Use concise imperative Conventional Commit style; keep changes scoped and avoid unrelated formatting churn. Never infer test success from a successful compile.
