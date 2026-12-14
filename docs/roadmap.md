# Incremental roadmap

1. Bootstrap the .NET 11 solution, TUnit tests, offline fixtures and CI. Implement import and inventory first. Document CLI usage and verify test discovery, package compatibility and build layout against the [development conventions](development-conventions.md).
2. Request planner, typed MusicBrainz client, global gate, backoff, SQLite cache, cancellation and offline/resume integration tests. Implement release lookup and track matching as first vertical slice.
3. Recording fallback and conservative release/recording search, review workflow and manual mappings. Measure coverage and expose conflicts.
4. Duration and release-date reports; year/artist/album summaries, known vs estimated metrics, deterministic machine-readable exports.
5. Optional generic historical adjustment contract, separate from metadata resolution; prove count conservation for redistribution and leave raw reports unchanged.
6. Optimize only after measured workloads; evaluate data dump and additional metadata later.

The CLI delivers the import, inventory, enrichment and review features from milestones 1 through 3. Milestone 4 adds duration and release-date reports. The ledger records the verified behavior and the remaining test maintenance tasks. [CLI usage](../README.md#review-unresolved-plays) · [Feature ledger](feature-ledger.md)

Independent delivery: [LMF-014](features/LMF-014.md) adds live CLI feedback;
[LMT-010](tasks/LMT-010.md) separates external integration libraries;
[LMF-015](features/LMF-015.md) adds native Last.fm acquisition. Deliver the
integration boundary before or alongside the importer. These do not require
M4 aggregation or M5 historical adjustments to be completed first.
