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

namespace HeapScope.Loaders.ClrMd;

/// <summary>
/// The data access component (DAC) matching the dumped runtime was not found locally and downloads are off
/// (ADR-017). The message names the runtime version and how to provide the file.
/// </summary>
public sealed class RuntimeComponentMissingException : Exception
{
    public RuntimeComponentMissingException()
    {
    }

    public RuntimeComponentMissingException(string message)
        : base(message)
    {
    }

    public RuntimeComponentMissingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <param name="hint">What to do first when installing the runtime would not help, or null.</param>
    public RuntimeComponentMissingException(string runtimeVersion, string fileName, IReadOnlyList<string> searched, string? hint = null)
        : base(BuildMessage(runtimeVersion, fileName, searched, hint))
    {
        RuntimeVersion = runtimeVersion;
        FileName = fileName;
        Searched = searched;
    }

    /// <summary>A DAC not found locally that the symbol server did not give either: why, and what to do.</summary>
    public RuntimeComponentMissingException(string runtimeVersion, string fileName, string message, Exception? innerException)
        : base(message, innerException)
    {
        RuntimeVersion = runtimeVersion;
        FileName = fileName;
    }

    public string? RuntimeVersion { get; }

    /// <summary>Why the DAC cannot be used, as a clause for a snapshot that opened without it (from its index cache); null for the usual words.</summary>
    public string? OpenCause { get; init; }

    /// <summary>What to do for a snapshot that is open already; null when the message itself says it.</summary>
    public string? OpenStep { get; init; }

    public string? FileName { get; }

    public IReadOnlyList<string> Searched { get; } = [];

    private static string BuildMessage(string runtimeVersion, string fileName, IReadOnlyList<string> searched, string? hint)
    {
        // ClrMD reads some core files' runtime version as 0.0; such a version is not named.
        var known = !runtimeVersion.StartsWith("0.0", StringComparison.Ordinal);
        var version = RuntimeRelease.Of(runtimeVersion);
        var runtime = known ? $".NET {version}{(version == runtimeVersion ? string.Empty : $" ({runtimeVersion})")}" : "a .NET runtime whose version it does not record";
        var install = RuntimeRelease.OutOfSupport(runtimeVersion) is { } old
            ? $"{old} gets no security updates any more, so rather than install it, let HeapScope download the file (see below)"
            : $"Install {(known ? $"the .NET {version} runtime" : "that runtime")}";
        return $"This dump was taken from {runtime}, and the matching {fileName} was not found on this machine. " +
            (hint is null ? "" : hint + " ") +
            $"{install}, or copy {fileName} from that runtime's folder into the DAC folder (on the Settings page in the app, or --dac-folder on the command line); a copy next to the dump is used once you trust it. " +
            "Downloading it from Microsoft's symbol server is off by default: turn on Download missing DACs from Microsoft on the Settings page, or add --allow-symbol-server on the command line. " +
            // Run with sudo, a folder or opt-in saved in the app is ignored, so the command line is the way.
            (HeapScope.Core.InvokingUser.Current is null ? string.Empty : "Run with sudo, HeapScope ignores a DAC folder and a download choice saved in the app: give --dac-folder or --allow-symbol-server. ") +
            $"Searched: {(searched.Count == 0 ? "nothing" : string.Join("; ", searched))}.";
    }
}
