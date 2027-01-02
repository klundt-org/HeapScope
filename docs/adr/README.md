# Architecture Decision Records

Each ADR: context, decision, consequences. ADR-001 to ADR-014 were decided with the product owner before sprint 0.1.
One file per ADR since sprint 3.8; amendments stay inside the ADR they amend, and its title and line here say "amended
by" the later ADR. A new ADR takes the next number and a line in this index ([ARCHITECTURE.md](../ARCHITECTURE.md)
section 13 links here).

- [ADR-001](ADR-001-platform-net-10-wpf-windows-x64.md) Platform: .NET 10, WPF, Windows x64 (amended by ADR-025: Avalonia on Windows, Linux and macOS)
- [ADR-002](ADR-002-target-processes-modern-net-only.md) Target processes: modern .NET only (amended in 4.7, 5.2, 5.3 and 5.6: the runtimes tested, 6 to 11)
- [ADR-003](ADR-003-snapshot-types-full-dumps-and-gcdumps-behind-one-abstraction.md) Snapshot types: full dumps and gcdumps behind one abstraction
- [ADR-004](ADR-004-scale-target-medium.md) Scale target: Medium (amended 2026-10-22)
- [ADR-005](ADR-005-compact-struct-of-arrays-object-graph.md) Compact, struct-of-arrays object graph
- [ADR-006](ADR-006-on-disk-index-cache.md) On-disk index cache (amended by ADR-041)
- [ADR-007](ADR-007-out-of-process-worker.md) Out-of-process worker (amended by ADR-025)
- [ADR-008](ADR-008-headless-core-and-cli.md) Headless core and CLI (amended in sprint 4.8: the JSON output's format)
- [ADR-009](ADR-009-application-stack.md) Application stack
- [ADR-010](ADR-010-diagnostics-libraries.md) Diagnostics libraries (amended in 3.12: the loader's own object walk, in 4.5: the second walk of GC handles, in 5.2: .NET 11's own walk, and in 5.5: the tables are counted, never walked past)
- [ADR-011](ADR-011-build-hygiene.md) Build hygiene
- [ADR-012](ADR-012-git.md) Git (amended in sprints 3.7 and 4.8: the release workflow)
- [ADR-013](ADR-013-leaky-fixtures-as-source-of-truth.md) Leaky fixtures as source of truth
- [ADR-014](ADR-014-elevation.md) Elevation (amended in sprints 4.1, 4.1.1, 4.2 and 4.8: the Linux and macOS meaning; hidden by default; sudo keeps the user's folder)
- [ADR-015](ADR-015-adaptive-memory-modes.md) Adaptive memory modes (added 2026-10-22, follows from the ADR-004 amendment; amended in 4.7: a first load's references in a mapped temporary file; in 4.8: private and file-backed bytes in the log)
- [ADR-016](ADR-016-contracts-owns-the-wire-vocabulary.md) Contracts owns the wire vocabulary (added in sprint 0.1)
- [ADR-017](ADR-017-no-network-access-for-symbols-or-dac-by-default.md) No network access for symbols or DAC by default (added in sprint 0.1; amended by ADR-035, in sprint 4.8, and in 5.3: downloads kept in HeapScope's folder, and used with downloads off)
- [ADR-018](ADR-018-diffs-compare-per-type-totals-no-object-identity-across-dump.md) Diffs compare per-type totals; no object identity across dumps (added in sprint 1.4; amended by ADR-032)
- [ADR-019](ADR-019-the-ui-process-is-never-power-throttled.md) The UI process is never power-throttled (added in sprint 1.5)
- [ADR-020](ADR-020-inspections-are-analysis-plugins-with-declared-capabilities.md) Inspections are Analysis plugins with declared capabilities (added in sprint 1.6, amended in 4.6: what could not be read is said, in 4.7: the memory an inspection works in, in 4.12: an inspection that does not apply, and in 4.13: handlers piling up on an element in use)
- [ADR-021](ADR-021-live-monitoring-reads-eventcounters-in-the-front-end-s-proce.md) Live monitoring reads EventCounters in the front end's process (added in sprint 1.7)
- [ADR-022](ADR-022-license-agplv3-only-with-additional-terms-attribution-on-the.md) License: AGPLv3 only with additional terms, attribution on the main screen (added before sprint 1.8)
- [ADR-023](ADR-023-gcdump-capture-moves-to-the-worker.md) gcdump capture moves to the worker (added in sprint 1.9, amended by ADR-037: it stays in the front end)
- [ADR-024](ADR-024-retention-semantics-shared-by-paths-and-dominators.md) Retention semantics shared by paths and dominators (added in sprint 2.3)
- [ADR-025](ADR-025-ui-platform-avalonia-on-windows-linux-and-macos.md) UI platform: Avalonia on Windows, Linux and macOS (added in sprint 2.3.5, amends ADR-001; amended by ADR-039 and sprints 4.1, 4.2 and 4.7: capture on Linux and macOS, the system's memory and the tests there)
- [ADR-026](ADR-026-sharing-results-an-exported-analysis-analysis-only-by-defaul.md) Sharing results: an exported analysis, analysis only by default (added in sprint 2.3.5)
- [ADR-027](ADR-027-dominator-children-kept-the-tree-served-flattened.md) Dominator children kept; the tree served flattened (added in sprint 2.4)
- [ADR-028](ADR-028-allocation-traces-read-in-the-worker-from-eventpipe-allocati.md) Allocation traces read in the worker from EventPipe allocation ticks (added in sprint 2.5; amended in 2.5, 4.2.1 and 4.4)
- [ADR-029](ADR-029-analysis-path-per-snapshot-bookmarks-by-snapshot-file.md) Analysis path per snapshot; bookmarks by snapshot file (added in sprint 2.7; amended by ADR-044)
- [ADR-030](ADR-030-object-sets-as-the-analysis-subject.md) Object sets as the analysis subject (added in sprint 3.1)
- [ADR-031](ADR-031-similar-retention-and-the-key-paths-diagram.md) Similar Retention and the key paths diagram (added in sprint 3.2)
- [ADR-032](ADR-032-objects-of-two-snapshots-matched-by-address.md) Objects of two snapshots matched by address (added in sprint 3.3, amends ADR-018; amended by ADR-041 and in 5.3: dumps that do not record their time)
- [ADR-033](ADR-033-one-capture-per-process-at-a-time-runs-recorded-in-their-ses.md) One capture per process at a time; runs recorded in their session (added in sprint 3.4, amended in 4.7: the trace limit)
- [ADR-034](ADR-034-runtime-leak-detectors-and-the-unreachable-set.md) Runtime leak detectors and the unreachable set (added in sprint 3.5, amended in 4.5, 4.7, 5.2: runtime async, and 5.3: baselines that do not record their time)
- [ADR-035](ADR-035-a-dac-next-to-a-dump-is-loaded-only-once-trusted.md) A DAC next to a dump is loaded only once trusted (added in sprint 3.6, amends ADR-017; amended by ADR-041 and in 5.3: a downloaded DAC is searched first)
- [ADR-036](ADR-036-index-caches-signed-with-a-per-user-key.md) Index caches signed with a per-user key (added in sprint 3.7; amended by ADR-041)
- [ADR-037](ADR-037-live-sources.md) Live sources (added in sprint 3.8, amended in 4.3 and 4.7, amends ADR-023)
- [ADR-038](ADR-038-skiasharp-native-library-without-the-dng-sdk.md) SkiaSharp's native library without the DNG SDK (added 2026-10-30, outside a sprint)
- [ADR-039](ADR-039-distribution.md) Distribution (added in sprint 3.9, amends ADR-025; amended by ADR-042, in 5.2: the tool runs on a newer .NET, in 5.4: dnx and winget, and in 5.5: a workflow to copy)
- [ADR-040](ADR-040-visual-design.md) Visual design (added in sprint 3.10)
- [ADR-041](ADR-041-older-index-cache-in-place-of-a-rebuild-without-a-dac.md) An older index cache in place of a rebuild without a DAC (added in sprint 3.12, amended in 4.5 and 4.7, amends ADR-006, ADR-032, ADR-035 and ADR-036)
- [ADR-042](ADR-042-tutorial-sample-and-lessons-as-catalogs.md) The tutorial: a shipped sample and lessons, both catalogs (added in sprint 3.13, amends ADR-039)
- [ADR-043](ADR-043-dump-values-in-logs-by-consent.md) Dump values in logs, by consent (added in sprint 3.13.2)
- [ADR-044](ADR-044-a-workspace-per-open-snapshot.md) A workspace per open snapshot (added in sprint 4.9, amends ADR-029; amended by ADR-045)
- [ADR-045](ADR-045-analysis-tabs.md) Analysis tabs (added in sprint 4.10, amends ADR-044)
- [ADR-046](ADR-046-sunburst-and-tree-charts.md) The sunburst and the tree charts (added in sprint 4.11)
- [ADR-047](ADR-047-the-whole-process-s-memory.md) The whole process's memory (added in sprint 6.1)
