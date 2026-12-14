# Incremental roadmap

1. Bootstrap the .NET 11 solution, TUnit tests, offline fixtures and CI. Implement import and inventory first. Document CLI usage and verify test discovery, package compatibility and build layout against the [development conventions](development-conventions.md).
2. Request planner, typed MusicBrainz client, global gate, backoff, SQLite cache, cancellation and offline/resume integration tests. Implement release lookup and track matching as first vertical slice.
3. Recording fallback and conservative release/recording search, review workflow and manual mappings. Measure coverage and expose conflicts.
4. Duration and release-date reports; year/artist/album summaries, known vs estimated metrics, deterministic machine-readable exports.
5. Optional generic historical adjustment contract, separate from metadata resolution; prove count conservation for redistribution and leave raw reports unchanged.
6. Optimize only after measured workloads; evaluate data dump and additional metadata later.

Milestones 1 through 3 are implemented. The [README](../README.md#review-unresolved-plays) shows how to plan lookups, enrich plays and review manual mappings. The [feature ledger](feature-ledger.md) records Milestone 3 verification. Milestone 4 adds duration and release-date reports.
