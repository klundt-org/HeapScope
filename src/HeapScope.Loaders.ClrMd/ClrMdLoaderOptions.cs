// HeapScope
// Copyright (C) 2026 Ray Klundt
// https://github.com/klundt-org/HeapScope
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as published
// by the Free Software Foundation, version 3 only, with additional terms
// under Section 7 of that license.
//
// Additional terms, including attribution requirements, apply.
// See the ADDITIONAL-TERMS.md file distributed with this program.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU Affero General Public License for more details.
//
// You should have received a copy of the GNU Affero General Public License
// along with this program (see the LICENSE file). If not, see
// <https://www.gnu.org/licenses/>.
//
// Commercial licenses are available. See COMMERCIAL.md.

using HeapScope.Core.Loading;

namespace HeapScope.Loaders.ClrMd;

/// <summary>Options of the full dump loader (ARCHITECTURE.md 6.5, ADR-017).</summary>
public sealed record ClrMdLoaderOptions
{
    /// <summary>Default cap of ClrMD's dump data cache, measured (same speed, half the memory).</summary>
    public const long DefaultMaxDumpCacheBytes = 512L * 1024 * 1024;

    /// <summary>Upper bound of ClrMD's dump data cache in bytes.</summary>
    public long MaxDumpCacheBytes { get; init; } = DefaultMaxDumpCacheBytes;

    /// <summary>A user folder searched for the data access component (DAC), configuration <c>Symbols:DacFolder</c>.</summary>
    public string? DacFolder { get; init; }

    /// <summary>
    /// Opt-in (configuration <c>Symbols:AllowMicrosoftSymbolServer</c>, default off): when no local DAC matches, let
    /// ClrMD download it from Microsoft's symbol server. Sends module identifiers, never dump contents.
    /// </summary>
    public bool AllowMicrosoftSymbolServer { get; init; }

    /// <summary>
    /// Whether the user still allows downloads now: a snapshot's field reader opens its dump later, perhaps
    /// hours after the load, and a download the user turned off since must not happen. Null: <see cref="AllowMicrosoftSymbolServer"/> alone.
    /// </summary>
    public Func<bool>? AllowMicrosoftSymbolServerNow { get; init; }

    /// <summary>Whether a missing DAC may be downloaded at this moment: the opt-in, still on.</summary>
    public bool DownloadsAllowed => AllowMicrosoftSymbolServer && (AllowMicrosoftSymbolServerNow?.Invoke() ?? true);

    /// <summary>
    /// The locator asked for a missing DAC, and for nothing else, when <see cref="AllowMicrosoftSymbolServer"/> is on; null means ClrMD's own, which
    /// reaches Microsoft's symbol server. Tests pass their own, to tell a failed download from a DAC that fails to load.
    /// </summary>
    internal Microsoft.Diagnostics.Runtime.IFileLocator? SymbolServerLocatorForTests { get; init; }

    /// <summary>
    /// Hands the walk to ClrMD's own at the object with this number (counted over the whole walk, from 1) as though its method
    /// table could not be read: tests prove the fallback builds the same graph.
    /// </summary>
    internal long? FallBackAtObjectForTests { get; init; }

    /// <summary>
    /// Gives the object with this number a length that runs past its segment, as a damaged array or string would: tests prove it is counted as unreadable and its segment as incomplete.
    /// </summary>
    internal long? OverrunAtObjectForTests { get; init; }

    /// <summary>
    /// Folders holding installed shared runtimes (<c>...\shared\Microsoft.NETCore.App</c>). Null means the machine
    /// defaults (<c>DOTNET_ROOT</c> and Program Files); tests pass their own.
    /// </summary>
    public IReadOnlyList<string>? InstalledRuntimeRoots { get; init; }

    /// <summary>
    /// Whether the dumped runtime's own folder (a path recorded in the dump) is searched first. Always true in the
    /// product; tests turn it off to simulate a dump from another machine.
    /// </summary>
    public bool SearchDumpedRuntimeDirectory { get; init; } = true;

    /// <summary>
    /// The folder of the runtime HeapScope carries when it runs self-contained, searched last; null when it
    /// runs on a shared runtime, which is an installed runtime already. Tests pass their own.
    /// </summary>
    public string? OwnRuntimeDirectory { get; init; } = DacLocator.RunningSharedFolder() is null ? AppContext.BaseDirectory : null;

    /// <summary>
    /// Told which DAC each runtime was created with, by the loader and by the field reader, which opens the dump again
    /// later. The worker logs it; the loaders stay free of logging.
    /// </summary>
    public Action<DacChoice>? DacChosen { get; init; }

    /// <summary>
    /// Told why no DAC was used, with the version, the identity looked for and where: the refusal itself is short. The worker logs it.
    /// </summary>
    public Action<string>? DacMissing { get; init; }

    /// <summary>
    /// Told each request to Microsoft's symbol server and its outcome, and anything that kept downloads or a file downloaded before from
    /// being used. The worker logs it as a warning.
    /// </summary>
    public Action<string>? DownloadNote { get; init; }

    /// <summary>
    /// Whether the DAC with this SHA-256 (lower-case hex) may be loaded from next to the dump. A DAC there
    /// came with the dump, so it is native code from whoever made the dump: it is loaded only when the user trusted it or
    /// HeapScope's own capture copied it. Null trusts none.
    /// </summary>
    public Func<string, bool>? IsTrustedDac { get; init; }

    /// <summary>
    /// The private folder a trusted DAC from next to the dump is copied into before it is loaded, so the file loaded is
    /// the file hashed. Null: <c>HeapScope/dac</c> in the user's local application data.
    /// </summary>
    public string? TrustedDacCopyFolder { get; init; }

    /// <summary>
    /// The folder downloads go to, and where a DAC downloaded before is found, with downloads on or off. Null:
    /// <see cref="HeapScope.Core.HeapScopeFolders.Downloads"/> of the default folders.
    /// </summary>
    public string? DownloadFolder { get; init; }

    /// <summary>
    /// Whether the GC handles of a Server GC process are walked a second time (configuration <c>Worker:SecondHandleWalk</c>, default on). Off, they count as not checked: for a dump the walk cannot get through.
    /// </summary>
    public bool SecondHandleWalk { get; init; } = true;

    /// <summary>
    /// A folder for the references' temporary file: they are written there as they are read and the file is mapped, so the
    /// load never holds them twice. The file lives as long as the graph: until the load switches to the mapped cache, or,
    /// for a snapshot kept in memory, until it closes. Null keeps them in memory.
    /// </summary>
    public string? EdgeFolder { get; init; }

    /// <summary>
    /// Told the dump's path and why when a load keeps its references in memory instead of <see cref="EdgeFolder"/> (no
    /// space, the file failed): when it happens, so a load that fails afterwards still says so. The worker logs it.
    /// </summary>
    public Action<string, string>? EdgesKeptInMemory { get; init; }

    /// <summary>Reads GC handles as from a dump that does not record its processors (a core file), for tests.</summary>
    internal bool IgnoreProcessorsForTests { get; init; }
}
