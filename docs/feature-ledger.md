# Feature ledger

Last reviewed: 2026-12-14. This is a manually maintained overview, not an
automatic reflection of implementation, CI or feature-flag state.

The [roadmap](roadmap.md) defines delivery order, the [requirements](requirements.md)
define expected behavior, and this ledger tracks delivery status. IDs are stable
and are never recycled. Use LMF for features, LMB for bugs and LMT for tasks.

## Features

| Feature | Status | Plan or specification | Notes |
| --- | --- | --- | --- |
| LMF-001: Scrobble import and validation | Status unverified | [R1](requirements.md#functional-requirements) · [Data contract](data-contract.md#input-v1) | M1. Core JSON/directory/ZIP loader and raw event model exist; verify build, diagnostics, provenance, duplicates and input edge cases. No acceptance evidence yet. |
| LMF-002: Entity inventory and MBID coverage | Planned | [R2](requirements.md#functional-requirements) | M1. Distinguish occurrences, distinct comparison keys and valid GUIDs; expose conflicts, missing IDs and potential duplicates. |
| LMF-003: Album-first request planning | Planned | [R3, R9](requirements.md#functional-requirements) · [Resolution flow](architecture.md#resolution-flow) | M2. Deduplicate lookups and support dry-run estimates. Depends on LMF-002. |
| LMF-004: MusicBrainz client and request safety | Planned | [API policy](musicbrainz-policy.md) · [Nonfunctional requirements](requirements.md#nonfunctional-requirements) | M2. Shared request gate, one in-flight request, 1200 ms interval, User-Agent, bounded retry/backoff, cancellation and synthetic HTTP tests. |
| LMF-005: SQLite cache, checkpoints and offline mode | Planned | [R5, R9](requirements.md#functional-requirements) · [Architecture](architecture.md) | M2. Cache successes, preserve evidence and resume safely; offline mode must make zero HTTP requests. Depends on LMF-004 for live integration. |
| LMF-006: Release lookup and track matching | Planned | [R3](requirements.md#functional-requirements) · [Resolution flow](architecture.md#resolution-flow) | M2. Verify release and recording identities; retain release-track length, track position and ambiguity. Depends on LMF-003–005. |
| LMF-007: Recording lookup and conservative text search | Complete | [R4](requirements.md#functional-requirements) · [Resolution tests](../tests/LastFmNormalizer.Core.Tests.Integration/RecordingResolutionTests.cs) | M3. Verified ID fallback, paginated search, offline replay and conditional dry-run requests. |
| LMF-008: Match review and manual mappings | Complete | [R4, R5, R10](requirements.md#functional-requirements) · [Manual mappings](data-contract.md#manual-mappings-json-v1) · [CLI tests](../tests/LastFmNormalizer.Cli.Tests.Functional/CommandTests.cs) | M3. Verified scoped manual assignments, row/key coverage, and candidate evidence after search expiry or interruption. |
| LMF-009: Nominal duration calculation | Planned | [R6](requirements.md#functional-requirements) | M4. Verified release-track length first, recording fallback; unknown stays unknown. Report coverage and integer milliseconds. |
| LMF-010: Release dates and partial-date precision | Planned | [R7](requirements.md#functional-requirements) | M4. Preserve release and release-group dates; never invent missing month/day or infer actual listening date. |
| LMF-011: Aggregation and reproducible reports | Planned | [R8](requirements.md#functional-requirements) · [Output contract](data-contract.md#output-v1-proposal) | M4. Time-zone aware year/artist/album/track summaries, run provenance, counts, errors, match and duration coverage. Depends on LMF-009–010 for full enriched reports. |
| LMF-012: External historical adjustments | Planned | [R10](requirements.md#functional-requirements) · [Roadmap](roadmap.md) | M5. Optional versioned caller-owned adjustments, separate raw/adjusted reports, validation and count conservation for redistribution. No personal rules in public code. |
| LMF-013: Bulk data dump support | Deferred | [Roadmap](roadmap.md) · [API policy](musicbrainz-policy.md) | M6. Evaluate only after measured workload justifies an alternative to API/cache; no implementation commitment yet. |

### Milestone 3 verification

On 2026-12-14 with .NET SDK 11.0.100, `dotnet build LastFmNormalizer.sln --configuration Release` succeeded with zero warnings and errors. `dotnet test --solution LastFmNormalizer.sln --configuration Release --no-build` passed all 84 offline tests (24 unit, 37 integration, 23 CLI functional), with zero skipped. Running the documented mappings example against the synthetic fixture assigned one play manually and left two occurrences in one review item.

## Bugs and tasks

| Item | Status | Record or evidence | Notes |
| --- | --- | --- | --- |
| LMT-001: Solution, CLI and project bootstrap | Planned | [Roadmap](roadmap.md) · [Architecture](architecture.md) | M1. A core project exists; solution, CLI composition, central package management, analyzers and root build layout remain to be verified/implemented. |
| LMT-002: TUnit test infrastructure and synthetic fixtures | Planned | [Acceptance examples](requirements.md#acceptance-examples-for-first-milestone) · [Fixture](../tests/fixtures/scrobbles.json) · [Test conventions](development-conventions.md#testing) | M1. Fixture exists; add TUnit test projects by boundary, verify nested fixture discovery and runner compatibility, with no network in default suite. Acceptance examples for later features apply in their respective milestones. |
| LMT-003: CI build and test validation | Planned | [Roadmap](roadmap.md) · [Agent instructions](../AGENTS.md) | M1. Establish reproducible build/test commands and CI with the Microsoft.Testing.Platform runner; record SDK, discovered/passed counts and actual results. |
| LMT-004: CLI usage and milestone acceptance record | Planned | [Roadmap](roadmap.md) · [Data contract](data-contract.md) | M1. Document import/inventory CLI usage and verify M1 acceptance checks. Extend documentation as subsequent milestones ship. |
| LMT-005: Metadata workload measurement | Planned | [Roadmap](roadmap.md) · [API policy](musicbrainz-policy.md) | M6. Measure cache hits, calls, runtime and unresolved coverage on authorized local data; share only synthetic or explicitly approved non-personal evidence publicly. |
| LMT-006: Adopt Bogus and AutoFixture in existing tests | Planned | [Task](tasks/LMT-006.md) · [Test data conventions](development-conventions.md#fixtures-and-generated-data) | Audit the current checkout, verify TUnit compatibility, and refactor arbitrary data and SUT/test-object construction where appropriate. Existing Codex changes not yet visible on main. |
| LMT-007: Separate test projects by production subject and test level | Planned | [Task](tasks/LMT-007.md) · [Test taxonomy](development-conventions.md#taxonomy) | Audit the current checkout and establish the 1:N project layout for populated levels only; verify discovery and behavior preservation. Existing Codex changes not yet visible on main. |

No bugs are recorded at initialization. Add each reported bug to this section
using a new LMB ID and link its dedicated record.

**Recommended order:** M1 (LMT-001, LMT-002, LMF-001, LMF-002, LMT-003,
LMT-004), then M2 (LMF-003–006), M3 (LMF-007–008), M4 (LMF-009–011),
M5 (LMF-012), and M6 (LMT-005; LMF-013 only if justified). Within a
milestone, work can overlap where dependencies allow. Apply LMT-007 and
LMT-006 to existing tests before M1 acceptance (or in the next maintenance
slice if M1 is already implemented locally); classify/split first, then refactor
fixture construction. Coordinate with LMT-002–003 and avoid duplicating work. Start with M1; do not
make live MusicBrainz requests in that milestone.

## Statuses

- **Planned:** a plan exists; implementation has not been confirmed.
- **In progress:** implementation is underway.
- **Blocked:** work cannot continue until the noted blocker is resolved.
- **Complete:** implementation and its acceptance checks have been verified.
- **Deferred:** intentionally postponed.
- **Open:** a reported bug or requested task has not been verified complete;
  it may still need triage or a plan.
- **Status unverified:** a document or implementation exists, but its
  implementation/acceptance state has not been established.

Update the status and review date when work starts, blocks or completes; link
to the relevant plan, issue or evidence. Mark Complete only after actual
acceptance checks pass, and record the verification commands/results or link
to them. Do not mark unrelated work complete or infer completion from a
commit, code presence or CI alone. Keep detailed checklists in the plan or
issue rather than duplicating them here.

For larger items use linked design/plan documents; for individual bugs and
tasks use `docs/bugs/LMB-xxx.md` and `docs/tasks/LMT-xxx.md` as needed.
Record blockers explicitly, preserve unrelated entries and keep completed IDs
for traceability. Keep personal data and personal historical research in the
private workspace; this public ledger tracks reusable software only.
