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

namespace HeapScope.Core;

/// <summary>
/// HeapScope's own data folders, named in one place: the session library, logs, the index cache fallback, private DAC
/// copies, trace conversion, and the files at the root (the index cache key, trusted DACs, bookmarks). The root is
/// <c>%LOCALAPPDATA%\HeapScope</c> (the platform's local application data folder elsewhere), or the folder
/// <see cref="EnvironmentVariable"/> names, which every process HeapScope starts inherits; the worker also takes
/// <c>--data-folder</c>. Tests set it so nothing they do reaches the user's own folders. Run with sudo on Linux, the default is
/// the invoking user's folder, not root's (<see cref="InvokingUser"/>).
/// </summary>
public sealed class HeapScopeFolders
{
    /// <summary>Names another root for every HeapScope process started with it in its environment.</summary>
    public const string EnvironmentVariable = "HEAPSCOPE_DATA_FOLDER";

    private readonly bool _isDefault;

    /// <summary>Folders under <paramref name="root"/>, named by <paramref name="source"/> (for example <c>--data-folder</c>).</summary>
    public HeapScopeFolders(string root, string source = "an option")
        : this(root, source, isDefault: false)
    {
    }

    private HeapScopeFolders(string root, string source, bool isDefault)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
        Source = source;
        _isDefault = isDefault;
    }

    /// <summary>
    /// The folders this process uses unless told otherwise, read once at its start. A value of only spaces counts as unset
    /// a malformed variable must not stop every HeapScope process before it can log anything.
    /// </summary>
    public static HeapScopeFolders Default { get; } = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable))
        ? new HeapScopeFolders(Environment.GetEnvironmentVariable(EnvironmentVariable)!, EnvironmentVariable)
        : InvokingUser.Current is { } user
            ? new HeapScopeFolders(user.DataFolder, $"the default of {user.Name}, who ran it with sudo", isDefault: true)
            : new HeapScopeFolders(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HeapScope"), "the default", isDefault: true);

    /// <summary>Where <see cref="Root"/> came from, for the start lines: the default, the environment variable or an option.</summary>
    public string Source { get; }

    /// <summary>The root: the index cache key, the trusted DACs and the bookmarks live here.</summary>
    public string Root { get; }

    /// <summary>The session library's default root.</summary>
    public string Sessions => Path.Combine(Root, "sessions");

    /// <summary>The front ends' log files.</summary>
    public string Logs => Path.Combine(Root, "logs");

    /// <summary>Index caches of snapshots in folders HeapScope cannot write.</summary>
    public string Cache => Path.Combine(Root, "cache");

    /// <summary>
    /// Private copies of trusted DACs, one folder per SHA-256 (ADR-035). Run with sudo, root's own folder's, never the invoking
    /// user's: a copy the user could replace after its hash was checked would run as root.
    /// </summary>
    public string DacCopies => Path.Combine(InvokingUser.TrustFolder ?? Root, "dac");

    /// <summary>
    /// Files downloaded from Microsoft's symbol server when the user allows it (ADR-017), in the server's own layout. Where
    /// <see cref="DacCopies"/> is, for the same reason: a DAC in it is native code the worker loads.
    /// </summary>
    public string Downloads => Path.Combine(InvokingUser.TrustFolder ?? Root, "symbols");

    /// <summary>
    /// TraceEvent's <c>.etlx</c> files while a trace is read: the user's own temporary folder on Windows, HeapScope's
    /// data folder elsewhere, where the temporary folder is shared by every user; under another root,
    /// that root.
    /// </summary>
    public string Etlx => _isDefault && OperatingSystem.IsWindows()
        ? Path.Combine(Path.GetTempPath(), "HeapScope", "etlx")
        : Path.Combine(Root, "etlx");

    /// <summary>
    /// The references' temporary files of full dumps' loads: where <see cref="Etlx"/> goes, for the same reasons. One lives as
    /// long as its graph: until the load switches to the mapped cache, or, for a snapshot kept in memory, until it closes; the
    /// system deletes it when the worker dies (Windows), and elsewhere it has no name once open. About 4 bytes per reference.
    /// </summary>
    public string Edges => _isDefault && OperatingSystem.IsWindows()
        ? Path.Combine(Path.GetTempPath(), "HeapScope", "edges")
        : Path.Combine(Root, "edges");
}
