# Sprint 5.3 review: Linux dumps on Windows

Reviewers: solution-architect, senior-dev, gc-specialist, support-engineer (2026-12-24), on the sprint's changes against `develop`.
Each reviewer confirmed the fixes of its own findings in the code (2026-12-24); the second round's four Moderates (M17 to M20) were fixed and
confirmed too, and no High or Moderate finding is open.
The owner granted the sprint autonomy through its merge: Moderate findings take their recommended decision, marked "decided
autonomously".

## High

- H1 (support-engineer) The log could not back up a refused Linux dump: not the runtime's version or build id, the file asked for, the
  folder, nor whether Microsoft had no file or could not be reached. ClrMD swallows a network failure and answers "not found", so the
  refusal could blame the wrong thing. Fixed: `SymbolServerLocator` reads ClrMD's own trace of each request, a refusal logs what was wanted
  and where it was looked for (`ClrMdLoaderOptions.DacMissing`), and a failed request is told apart from "no file". Tests:
  `Every_answer_of_the_symbol_server_is_told_apart`, `Microsoft_answers_that_it_has_no_file_for_an_unknown_build` (over the network).

## Moderate

All decided autonomously: fix now.

- M1 (support-engineer) A Linux dump open from its saved index, without its DAC, gave a refusal that contradicted itself and said to open
  the dump again while it was open. Fixed: `OpenCause` and `OpenStep`. Test:
  `A_Linux_dump_open_on_Windows_without_its_DAC_says_to_close_it_first`.
- M2 (senior-dev, support-engineer) A folder that cannot be written, or a TLS failure, was blamed on the network. Fixed: the folder has its own
  message, the reason is the innermost one. Test: `A_folder_that_cannot_be_used_is_named_and_not_the_network`.
- M3 (support-engineer) INSTALL.md's "A missing DAC" offered steps that do nothing for a Linux dump on Windows. Fixed: it says which apply.
- M4 (three reviewers) Purge all failed on a DAC HeapScope itself had loaded. Fixed: when there are downloads it closes the open full dumps
  first, and its question says so. Test: `Purge_all_closes_open_dumps_that_may_hold_a_downloaded_file_and_says_so`.
- M5 (support-engineer) The consent text said name, time stamp and size; a Linux dump's request sends a build id. Fixed everywhere (a
  draft for the owner, approved 2026-12-24).
- M6 (senior-dev) Purge all followed a `symbols` folder that is a link. Fixed: left alone, and said. Test:
  `Purge_all_leaves_a_linked_download_folder_alone_and_says_so`.
- M7 (senior-dev) Files that could not be listed were reported as deleted. Fixed: the folder is named among what stayed.
- M8 (three reviewers) A download that was cut short was used again. Fixed: an image that is not whole is not used, and is replaced when
  downloads are on. Tests: `A_download_that_was_cut_short_is_named_as_damaged_and_not_used`, `An_ELF_image_is_whole_when_its_section_headers_are_there`.
- M9 (solution-architect) Downloads could go to a network folder. Fixed: a fixed disk of this computer only, as for every DAC.
- M10 (senior-dev) `container-dump.sh` could remove a container or cluster it had not made. Fixed: its trap is set after it made one.
- M11 (gc-specialist, support-engineer) CI opened one of the dumps it took, and the guide was wrong for Alpine on Linux. Fixed: every dump is
  checked to be whole, all but Alpine's are opened on Linux with the known count, and the guide says an Alpine dump opens on Windows.
  By hand, 2026-12-24: dumps of Microsoft's .NET 8.0.34, 9.0.23 and 11.0.1 containers and of a Server GC one (10.0.16) passed
  `build/check-linux-dump.sh` on Windows, as an Alpine one had.
- M12 (senior-dev) The use of a DAC downloaded before, its order and its release were untested for a dump of the same system. Fixed. Test:
  `A_DAC_downloaded_before_is_used_with_downloads_off_and_let_go_when_the_reader_closes`.
- M13 (solution-architect) A change to `docs/containers.md` alone skipped the job that runs its commands. Fixed: it counts as code.
- M14 (gc-specialist) Growth's "another process" warning compares id and name, which are 1 and `dotnet` in every container. Fixed: the frozen
  objects tell the runs apart, as in Compare. Test: `Growth_against_another_container_with_the_same_process_id_says_so`, and seen on two
  real container dumps.
- M15 (gc-specialist) A file's time was taken as the capture time in the growth inspections, object matching and `trend`, so a copied dump
  could be refused. Fixed: a file's time refuses nothing, and a note says the order is unknown. Test:
  `Types_that_grew_since_the_baseline_are_named_and_framework_or_small_growth_is_not`.
- M17 (support-engineer, second round) The message for a folder that cannot be used dropped the .NET version and the other ways out, and
  suggested a data folder that would lose the settings. Fixed. Tests: `A_folder_for_downloads_that_cannot_be_used_leaves_the_other_ways_named`.
- M18 (support-engineer, second round; older than 5.3) A failed download's log left out the local files looked at. Fixed.
- M19 (gc-specialist, solution-architect, second round) M15's fix left object matching without a caution, in Compare, `diff` and `set`. Fixed in
  all three. Tests: `A_baseline_that_is_later_only_by_its_files_time_is_matched_with_a_caution`,
  `A_later_baseline_is_warned_about_only_when_its_time_is_a_files`.
- M20 (gc-specialist, second round) The file time note hid M14's warning. Fixed: both are said.
- M16 (senior-dev; older than 5.3) A module path in a dump could make HeapScope contact a network share (`InterfaceNames`). Fixed: the path
  must be a local one first.

Also fixed, though Low, since it guards the owner's condition for the uploaded dump: the check that no CI variable is in it missed
names with an underscore.

## Low

Listed, not fixed, unless the Markdown sweep covered them (marked).

- L1 A build id is matched by the end of the folder's name.
- L2 Nothing says that a DAC folder is ignored for a Linux dump, except the log.
- L3 With `sudo` and a moved data folder, downloads go to root's own folder, not the moved one, and Purge all deletes them there.
- L4 In CI a Kubernetes failure hides the Windows job's result, since the upload comes after it.
- L5 ADR-035, `security-privacy.md` and `DacLocator`'s summary did not mention downloads made before (corrected in the sweep).
- L6 Purge all's question does not list the downloads apart.
- L7 The guide has no help for a collect that fails.
- L8 `check-linux-dump.sh` loses the CLI's exit code inside a substitution, and its cache pattern misses two sidecars.
- L9 The new jobs keep no test result files, and depend on outside servers without a retry.
- L10 A dump that records no runtime build id gets the "Linux distribution" message.
- L12 A Windows DAC cut inside its headers is not recognized as a damaged download; its message still says to delete it.
- L13 A slow request to the symbol server holds up the requests of other dumps.
- L14 Purge all explains a linked `symbols` folder with "usually because another program has them open".
- L15 No test replaces a damaged download, lists an unreadable folder, or gives `InterfaceNames` a network path.
- L16 `container-dump.sh` leaves a container behind that was created and could not start.
- L18 A download that cannot be saved is said, but its next step still names the network.
- L19 Two dumps of one run in reverse order, the later with over twice the frozen objects, are refused as two runs with no word on the order.
- L20 `SetOrderTests` does not cover which dump is the earlier one for `dead` and for `new`.
- L17 CI does not open the Alpine dump on Windows (the owner's exception covers one dump).
- L11 `TestedRuntimes.cs` words the older versions differently from the README.

## Markdown sweep

Changed: README.md, INSTALL.md, RELEASE-NOTES.md, the CLI's README and package notes, docs/ARCHITECTURE.md, BACKLOG.md, DEVELOPER.md,
SPRINTS.md, USER-GUIDE.md, trial.md, containers.md (new), ADR-002, 017, 025, 032, 034 and 035, code-map.md, logging.md,
security-privacy.md, design/info-text.md and reviews/sprint-5.2.md. The others needed nothing. No new third-party package.

## Gate

2026-12-24: pass, 0 warnings, 2,512 tests. The known answers were not compared on this machine, which has no jq; CI compares them.
