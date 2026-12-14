# Contributor and coding-agent instructions

- Read the requirements, architecture, data contract, MusicBrainz policy and roadmap first.
- Target .NET 11 for all C# projects. Propose framework upgrades separately. Use nullable reference types and idiomatic async/cancellation. Prefer small cohesive modules, not speculative abstractions.
- Practice TDD: first express observable behavior with examples and failing tests, then implement and refactor. Use TUnit for test projects. Run build and tests and report actual results.
- Group tests by production project and test type under `tests/<ProductionProject>.Tests.<Type>/`. Add a project when the first test of that type is needed.
- Prefer AutoFixture to construct the system under test and inject test objects. Use locally seeded Bogus generators for arbitrary values. Keep values that define the example explicit.
- Keep domain rules deterministic and independent of HTTP, filesystem, SQLite and clock; inject those at boundaries. Use a single shared request gate for all MusicBrainz requests including retries.
- Never commit actual listening history, user names in fixtures, secrets, private ledgers or generated reports. No personal campaign dates or artist exceptions in public source/tests/docs.
- Do not mutate source events or silently merge ambiguous identities. Record matching evidence and distinguish facts, estimates, and user overrides. Preserve unknown data as unknown.
- No live API calls in default tests or CI. Use synthetic HTTP responses and an injectable TimeProvider; live smoke tests require explicit opt-in.
- Work in incremental, reviewable changes. Update docs for behavior changes. Do not invent completion, test results or metadata.

## Feature tracking

Consult [docs/feature-ledger.md](docs/feature-ledger.md) before planning or implementing work. Add or update the relevant stable ID, status and review date when work is planned, starts, becomes blocked or completes. Link the plan and verification evidence; mark Complete only after acceptance checks are verified. Preserve unrelated entries and keep detailed checklists in the plan or issue. Include the ledger update with the corresponding change; no personal data in the public ledger.

## Contribution conventions

Follow [CONTRIBUTING.md](CONTRIBUTING.md) and [development conventions](docs/development-conventions.md) for project layout, coding style, parameter design, semantic logging, feature flags, test organization and validation. Apply these to new code; do not mechanically refactor unrelated code.

- Use four-space indentation, file-scoped namespaces, one top-level type per file where practical, using directives outside namespaces, and a final newline. Abstract classes and records end in `Base`. Use StyleCop and central package versions.
- Review signatures with more than three parameters; avoid primitive obsession and boolean control parameters. Optional parameters last; optional cancellation is `CancellationToken cancellationToken = default` and last. Optional typed loggers use `ILogger<T>? logger = null` with `NullLogger<T>.Instance`.
- Keep domain/application independent of logging providers; prefer boundary decorators or `X.Logging.cs` partials and source-generated structured events. Never log private payloads or credentials.
- Use temporary feature flags when meaningful for preserving existing behavior. Test both states and retire the flag and obsolete path together. Do not flag safety invariants.
- Use TUnit on Microsoft.Testing.Platform. Classify tests as Unit, Component or Acceptance; prefer member-specific partial/nested unit fixtures and `Should_ExpectedAction[_When_InitialCondition]` names. Await TUnit assertions. Verify discovery, test counts and failures, not just exit code. Keep tests deterministic and isolated.
- Prefer Bogus for arbitrary realistic data and AutoFixture for injecting/constructing SUTs, their dependencies and test data objects. Keep meaningful specification values explicit; verify TUnit fixture/data-source compatibility and isolate generated data.
- Organize runnable tests in a 1:N relationship to production projects: `<ProductionProject>.Tests.<Level>`, one project per actual test level for that subject. Use Unit, Component (integration), and Acceptance (functional) as the current taxonomy; do not create empty projects. Classify by boundary, not by namespace or use of a test double. Shared test support is test-only; cross-project acceptance tests belong to the owning entry point.
- Evaluate maintained packages before writing infrastructure; keep changes focused, preserve unrelated work, and use concise imperative Conventional Commit messages. Record actual verification and blockers.
