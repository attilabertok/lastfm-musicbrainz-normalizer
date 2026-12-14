# Incremental roadmap

1. Bootstrap the .NET 11 solution, TUnit tests, offline fixtures and CI. Implement import and inventory first. Document CLI usage and verify test discovery, package compatibility and build layout against the [development conventions](development-conventions.md).
2. Request planner, typed MusicBrainz client, global gate, backoff, SQLite cache, cancellation and offline/resume integration tests. Implement release lookup and track matching as first vertical slice.
3. Recording fallback and conservative release/recording search, review workflow and manual mappings. Measure coverage and expose conflicts.
4. Duration and release-date reports; year/artist/album summaries, known vs estimated metrics, deterministic machine-readable exports.
5. Optional generic historical adjustment contract, separate from metadata resolution; prove count conservation for redistribution and leave raw reports unchanged.
6. Optimize only after measured workloads; evaluate data dump and additional metadata later.

The CLI delivers the import, inventory, enrichment and review features from milestones 1 through 3. Milestone 4 adds duration and release-date reports. The ledger records the verified behavior and the remaining build and test infrastructure tasks. [CLI usage](../README.md#review-unresolved-plays) · [Feature ledger and verification](feature-ledger.md#verification-on-2026-12-14)
