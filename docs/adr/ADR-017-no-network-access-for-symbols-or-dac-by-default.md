# ADR-017 No network access for symbols or DAC by default (added in sprint 0.1; amended by ADR-035 and in sprint 4.8)

- Context: ClrMD can download the data access component (DAC) and symbols from Microsoft's symbol server, and it
  ships Azure.Identity and MSAL for that purpose. A download sends module identifiers off the machine, which
  conflicts with "never send anything" (section 12), yet a dump from a runtime version not installed locally
  cannot be read without the matching DAC.
- Decision: the ClrMD loader configures its symbol locator explicitly with no remote servers. It looks for the
  DAC in the locally installed runtimes, next to the dump, and in a user-configured folder. When the DAC is
  missing, the user gets a message naming the exact runtime version needed and how to obtain it. A per-user
  opt-in setting (`Symbols:AllowMicrosoftSymbolServer`, default off) may later enable downloads, with a privacy
  note shown when it is turned on.
- Consequences: dumps from machines with other runtime versions need a manual step unless the user opts in.
- Implemented in sprint 1.2 and confirmed by the product owner: `DacLocator` searches the dumped runtime's folder
  (only inside an installed runtime folder, see the amendment), the installed shared runtimes, the dump's folder and
  `Symbols:DacFolder`, and
  accepts a file only when its PE time stamp and image size match the dump's index. `LocalOnlyFileLocator` replaces
  ClrMD's default locator. The opt-in `Symbols:AllowMicrosoftSymbolServer` restores ClrMD's own lookup. A missing DAC
  fails with `RuntimeComponentMissing` (1009) naming the runtime version, the file and the folders searched. The UI and
  CLI read the `Symbols` section (the CLI also takes `--dac-folder` and `--allow-symbol-server`) and pass it to the
  worker on its command line; the worker reads options from its command line only, never from environment variables
  or settings files.
- Amended in the 1.2 review: the opt-in is per installation (appsettings next to the executable, or the CLI options),
  not per user. The privacy note is a warning logged by the client (shown on the CLI's stderr) and by the worker
  whenever downloads are on. Candidate folders are local fixed-drive paths only; the dumped runtime's folder counts only
  inside an installed runtime folder; `dac\<runtime file version>` next to the dump is a candidate (where capture keeps
  the target's DAC, sprint 1.1); every installed runtime folder is a candidate (the dump records the file
  version, folders use the product version) and the PE match picks the right one; when the dump records no index the
  file version must equal the runtime version.
- Amended in sprint 2.3.5 (review H1, M1): on Linux and macOS a path is local when the mount that holds it, after
  symbolic links are resolved, is a local disk (fixed, container overlays included, or tmpfs); network mounts (NFS,
  SMB, autofs, FUSE), `/proc`, `/sys` and `/dev` are refused, and a mount is checked before anything on it is looked at
  (`UnixLocalPath`). On Linux the mount types are read as text from `/proc/self/mountinfo` against a list of local
  types, so no mount is ever asked (a hung network mount cannot block a lookup); a mount that cannot be described is
  not local. A candidate image must be a local file of at least a header's size (pipes and devices never are).
  A Linux or macOS DAC is matched by the dump's build id or UUID: its own, or its runtime library's (`libcoreclr`) when
  the dump archives it that way; then the pair is accepted from an installed runtime folder, or elsewhere only when
  both files embed the same `@(#)Version` string. A DAC matched by build id is the exact build, so ClrMD's own version
  check, which reads some core files' version as 0.0, is skipped for it.
- Amended in sprint 3.6 (ADR-035): the dump's folder and `dac\<runtime file version>` beside it are searched last, and
  a DAC there is loaded only once trusted by its SHA-256.
- Amended in sprint 4.8 (peer review 4.5 H15; owner, 2026-11-26): the opt-in is per user again, as first decided, and the
  DAC folder can be set per user. Both are on the Settings page (and `heapscope-cli settings --saved-dac-folder <folder|none>`,
  `--symbol-server on|off`) and saved in `settings.json` (`HeapScopeSettings.DacFolder`, `AllowMicrosoftSymbolServer`).
  Downloads stay off by default and turn on only after the user confirms (the app asks with the privacy note, the command line
  needs `--yes`). The worker reads the two from the settings file it already follows (`--settings-folder`) at each load
  (`WorkerOptions.Symbols`), so a change reaches the next open without a restart; a file that cannot be read is no folder
  and downloads off. The command line and appsettings still win: `--dac-folder` or `Symbols:DacFolder` over the saved
  folder, and `--allow-symbol-server` or `Symbols:AllowMicrosoftSymbolServer` turn downloads on whatever is saved. The
  worker logs the lookup the first time a load uses it and whenever it changes, with where each value came from, as a
  warning when downloads are on; the client logs the warning at the worker's start too (the CLI's stderr). A saved folder
  must be a full path to a folder that exists, and never a network folder (which the locator would not search anyway).
- Amended in sprint 5.3 (owner, 2026-12-24): downloads go to `symbols` in HeapScope's data folder (`HeapScopeFolders.Downloads`; root's under
  sudo, as the trusted DAC copies are), not ClrMD's shared folder, and Purge all deletes them. A DAC downloaded before is used with
  downloads off too, since nothing is asked for: found by the build id its folder is named after, or by its time stamp and size
  (`DacLocator.FindDownloaded`), after the local folders and before one beside the dump. A Linux dump on Windows can be read this way
  only, with the Windows DAC Microsoft archives under the Linux runtime's build id, so its refusal names the opt-in; when Microsoft has none,
  as for a distribution's own .NET build, the message says that and to open the dump on Linux.
  Downloads go to a fixed disk of this computer only. A kept download that is shorter than its own headers say is not used, and is replaced
  when downloads are on (`DacLocator.IsWholeImage`): ClrMD writes a download straight to its place. ClrMD answers the same for a file the
  server does not have and for a server it cannot reach, and tells them apart only in its trace, so `SymbolServerLocator` reads that trace:
  a ClrMD update that rewords it must change `SymbolServerLocator.Read` (`CrossSystemDacTests` asks the real server and fails).
- Amended in 5.5.3: the opt-in no longer restores ClrMD's own lookup. Every dump is opened with `LocalOnlyFileLocator`, and `SymbolServerLocator` is
  made only when no DAC here matched, and asked for DACs only. Before, ClrMD could ask the server for any module of a dump while downloads were on,
  the user's own libraries' names included, even with the DAC here (found by reading the code, not seen happening). An open reader whose user turns
  downloads off asks for nothing more. The cost: metadata missing from a dump is not fetched.
