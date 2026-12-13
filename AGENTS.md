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
