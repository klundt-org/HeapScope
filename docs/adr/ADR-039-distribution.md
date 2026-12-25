# ADR-039 Distribution (added in sprint 3.9, amends ADR-025)

- Context: since 3.7, `release.yml` builds every runtime identifier for a release (on a published release until 4.8, which
  builds and runs it before it is public), self-contained (ADR-025),
  with SBOMs, checksums and attestations; 3.8.0 was the first release with builds attached. Sprint 3.9 decides who
  installs HeapScope, from where and in which forms (product owner, 2026-10-31). HeapScope is open source with no
  budget for certificates or store accounts, and CI has no macOS runners (2026-10-31).
- Decision:
  - Audience: developers and support engineers on Windows and Linux, x64, plus macOS packages marked untested (see the
    amendment below). Channel: GitHub Releases only.
  - Each release attaches a self-contained build of the app and the CLI (each with its worker, and since sprint 3.13 the
    tutorial's sample in `sample/`, ADR-042) for win-x64 as a `.zip`
    (Explorer opens it) and for linux-x64 as a `.tar.gz` (it keeps the executables' modes). No .NET install is needed.
  - The CLI is also a `dotnet tool`: one framework-dependent package for every system (`HeapScope.Cli`, command
    `heapscope-cli`, the .NET 10 runtime; installing it needs a .NET SDK), attached to the release and installed from the
    downloaded file only, through a `nuget.config` that clears every other source (3.9 review H1: the ID is not held on
    nuget.org yet, so a package of that name there could be installed instead). Capture
    stayed Windows only (Linux too since 4.1, macOS untested since 4.2); the tool is tested on x64 only and untested on macOS. A tool carries no worker executable, so
    the front end starts the worker's assembly through the `dotnet` host that runs it, a 64-bit one (it refuses a 32-bit
    host). This amends ADR-025's worker per runtime identifier: the tool's worker is framework-dependent.
  - Every file attached is listed in `SHA256SUMS` and attested; the shipped license files and the attribution strip
    (ADR-022) are unchanged in every form.
  - `INSTALL.md` takes a user from download to a first snapshot on each system.
- Refused or deferred:
  - Signing and notarizing the macOS packages: they need a paid Apple account.
  - Code signing on Windows: its yearly cost does not fit an open source project; `INSTALL.md` explains SmartScreen's
    warning for an unsigned download.
  - No update check in the app: the releases page lists the versions.
  - Backlog: nuget.org (needs an account; then the tool installs by name), winget, rpm, deb and AppImage, a single-file
    Windows build, a Linux `install.sh` with a desktop menu entry, smaller builds.
- Amended in sprint 3.10 (product owner, 2026-11-05): releases also attach `osx-arm64` and `osx-x64` as `.tar.gz`, where
  3.9 left them off. They are built on Linux and never run (Backlog "Testing on macOS"), so `release.yml` puts a note saying
  so at the top of the release's notes, and README and `INSTALL.md` say it too. `INSTALL.md`'s macOS steps are unconfirmed.
- Amended 2026-11-18 (3.13.1, product owner): the dotnet tool goes to nuget.org, uploaded by the owner from the release's
  attached package (Trusted Publishing from a workflow stays in the Backlog). The package's own license file, the one
  nuget.org shows, joins the AGPL with the additional terms and the commercial terms, since one file alone would show the
  AGPL without its additional terms; the package has a readme and release notes (rewritten for each version on nuget.org). The ID prefix `HeapScope.*` is requested from nuget.org.
  `INSTALL.md` installs by name from nuget.org, with the downloaded file kept as the second way.
- Consequences: a user verifies a download by its checksum and attestation, not a signature. The worker has two ways
  to start (its executable in a self-contained build, its assembly through `dotnet` in the tool), both covered by CI.
  Adding a channel later (nuget.org, winget) repackages these files and keeps the license files and checks.
- Amended in 5.2: the tool's programs (the CLI, its worker and the sample) roll forward to a newer major .NET (`RollForward` `Major`)
  where .NET 10 is not installed, so a machine with only .NET 11 runs it. .NET 10 is still used where it is there, and is what CI's
  tests run on; `build/check-tool.sh` checks that the package's three runtime settings say it, and `build/check-roll-forward.sh` runs the
  CLI and its worker on .NET 11 on a fixture's dump, on Windows and Linux. A later major is not checked until CI installs it. Self-contained builds are unaffected.
- Amended in 5.4: `dnx HeapScope.Cli -- <command>` runs the tool without installing it, and `build/check-tool.sh` checks it (the `--` keeps
  options `dnx` has too, such as `--yes`, for HeapScope). winget joins the
  channels, on the owner's word per release: `build/winget-manifest.sh` writes the files for Microsoft's winget-pkgs, which name the release's own
  zip and its checksum, and `build/check-winget.sh` installs that zip with winget, upgrades to it and removes it, in CI and
  in every release run, before it is public. In CI a failure blocks; in a release run it only warns, since a tag cannot move and a fault of
  winget must not hold up a release. Only full releases go to winget. The programs
  are portable ones whose folder winget puts on the PATH (`ArchiveBinariesDependOnPath`), since they need the files beside them. An upgrade removes
  the old version first (`UpgradeBehavior: uninstallPrevious`): winget 1.11 to 1.29 otherwise leaves the programs off the PATH after an upgrade
  (microsoft/winget-cli issue 6461), as the check found. The docs name
  winget once Microsoft has accepted the package. Still no installer and no signature.
- Amended in 5.5: the memory check for users' builds (`docs/memory-check.yml`) is a file to copy, not an action or a reusable workflow of ours: a team sees
  and owns every step, and nothing of theirs follows this repository's tags. Copies cannot be updated from here, so the file names the version of
  HeapScope it installs (the architecture tests keep it at this repository's), and what it uses of the CLI is a contract
  ([cli-output.md](../cli-output.md)).
