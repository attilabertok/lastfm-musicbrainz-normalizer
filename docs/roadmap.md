# Incremental roadmap

1. Bootstrap solution, .NET 8, TUnit, offline fixtures and CI. Implement import and inventory first. Establish reproducible tests and document CLI usage. Apply the [development conventions](development-conventions.md); verify TUnit discovery, package compatibility, and build layout.
2. Request planner, typed MusicBrainz client, global gate, backoff, SQLite cache, cancellation and offline/resume integration tests. Implement release lookup and track matching as first vertical slice.
3. Recording fallback and conservative release/recording search, review workflow and manual mappings. Measure coverage and expose conflicts.
4. Duration and release-date reports; year/artist/album summaries, known vs estimated metrics, deterministic machine-readable exports.
5. Optional generic historical adjustment contract, separate from metadata resolution; prove count conservation for redistribution and leave raw reports unchanged.
6. Optimize only after measured workloads; evaluate data dump and additional metadata later.

First Codex task: implement milestone 1 only. Start with acceptance examples R1/R2 and synthetic fixture; inspect existing files before scaffolding. Report build/test results and blockers. Do not make live API requests.
