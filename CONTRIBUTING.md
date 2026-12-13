# Contributing

Read [AGENTS.md](AGENTS.md), the [development conventions](docs/development-conventions.md), [requirements](docs/requirements.md), [architecture](docs/architecture.md), and [feature ledger](docs/feature-ledger.md) before starting work.

1. Identify or add the ledger ticket, specify observable behavior and acceptance examples, and agree on a bounded plan for substantive changes.
2. Write failing TUnit tests, implement the smallest useful behavior, and refactor without weakening coverage. Preserve unrelated work.
3. Run focused checks and the relevant broader suite. Report actual build, test discovery, pass/fail/skip counts, SDK version and any remaining blockers. Use synthetic data only in committed tests.
4. Update the ledger, documentation and verification record. Mark complete only after acceptance checks pass.
5. Commit focused changes with concise imperative messages, e.g. `feat(import): preserve source provenance`, `fix(cache): resume interrupted lookup`, `test(inventory): cover conflicting IDs`, or `docs: clarify matching policy`. In a PR, link the ticket and plan, describe the behavioral change, report validation, and explain compatibility or persistence migrations.

Use local paths to optional private inputs. Never publish actual listening history, local cache databases, user-specific rules, credentials or sensitive log output. Never make live MusicBrainz requests in default tests or CI.
