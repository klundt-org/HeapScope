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

/// <summary>What a region of a process's address space is.</summary>
public enum MemoryRegionKind
{
    /// <summary>Memory of this process alone.</summary>
    Private = 0,

    /// <summary>A file mapped into the process, such as a library: other processes can share it, and the system can drop it and read it again.</summary>
    File = 1,

    /// <summary>
    /// Memory mapped as data: shared with other processes, or a data file. A Windows dump does not say which, so neither is called the other.
    /// </summary>
    Mapped = 2,
}
