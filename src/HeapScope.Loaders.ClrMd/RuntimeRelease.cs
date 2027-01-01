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

using System.Globalization;

namespace HeapScope.Loaders.ClrMd;

/// <summary>What a user can look up about the runtime of a dump, which records only the file version of its runtime.</summary>
public static class RuntimeRelease
{
    /// <summary>
    /// The release a runtime's file version is of, as Microsoft lists it: 6.0.3624.51421 is 6.0.36 (the last two digits are the year it was
    /// built), and a major version's first release has the year alone (6.0.21.52210 is 6.0.0). A version of another shape as it is.
    /// </summary>
    public static string Of(string runtimeVersion) =>
        Version.TryParse(runtimeVersion, out var version) && version.Major >= 5 && version.Revision > 0 && version.Build is >= 20 and < 10_000 && version.Build % 100 >= 20
            ? string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor}.{version.Build / 100}")
            : runtimeVersion;

    /// <summary>
    /// The .NET whose runtime gets no security updates any more, such as ".NET 6", so that no advice is to install it; else null. Microsoft's
    /// support of .NET 8 and 9 ended on 2026-11-10; that of .NET 10 and 11 ends on 2028-11-14.
    /// </summary>
    public static string? OutOfSupport(string? runtimeVersion) =>
        Version.TryParse(runtimeVersion, out var version) && version.Major is >= 5 and <= 9
            ? string.Create(CultureInfo.InvariantCulture, $".NET {version.Major}")
            : null;
}
