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

namespace HeapScope.Analysis.Inspections;

/// <summary>
/// Which runtime's field the delegates of a run kept their invocation list in, for the log: a detector that reads the wrong one
/// sees no subscribers, so a contested answer is traced to what was read.
/// </summary>
internal sealed class DelegateLayouts
{
    /// <summary>By <c>_invocationList</c> (until .NET 10).</summary>
    public long ByList { get; set; }

    /// <summary>By <c>_helperObject</c> (.NET 11).</summary>
    public long ByHelper { get; set; }

    /// <summary>Neither field was there, or what it holds is no object of the dump.</summary>
    public long Unread { get; set; }

    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"delegates read: {ByList} by {RuntimeLayouts.Delegates.InvocationList}, {ByHelper} by {RuntimeLayouts.Delegates.HelperObject}, {Unread} of neither or damaged");
}
