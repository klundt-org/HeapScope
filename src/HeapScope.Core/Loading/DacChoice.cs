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


namespace HeapScope.Core.Loading;

/// <summary>
/// Which data access component (DAC) read a full dump, and why it was trusted: a wrong DAC is
/// the main way a dump is misread, and a download from the symbol server is a privacy-relevant event (ADR-017).
/// </summary>
/// <param name="DumpPath">The dump it reads.</param>
/// <param name="Path">The DAC file loaded.</param>
/// <param name="Rule">Why the file was accepted (for example "own build id", "time stamp and image size").</param>
/// <param name="Candidates">Every file looked at, with why each was or was not used.</param>
public sealed record DacChoice(string DumpPath, string? Path, string Rule, IReadOnlyList<string> Candidates)
{
    /// <summary>The <see cref="Rule"/> of a DAC this open asked Microsoft's symbol server for.</summary>
    public const string DownloadedNow = "downloaded from Microsoft's symbol server";

    /// <summary>The <see cref="Rule"/> of a DAC an earlier open downloaded, found on this machine.</summary>
    public const string DownloadedBefore = "downloaded before from Microsoft's symbol server";

    /// <summary>True when this open asked the symbol server for the DAC, which told Microsoft which runtime the dump is of.</summary>
    public bool Downloaded => Rule == DownloadedNow;
}
