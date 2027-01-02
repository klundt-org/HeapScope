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

namespace HeapScope.Architecture.Tests;

internal static class RepoPaths
{
    public static string Root => global::HeapScope.Tests.Shared.RepoRoot.Path;

    /// <summary>
    /// Every file of this repository's working folder, without what tools write, packages, and folders that are repositories of their
    /// own; the planning documents in <c>internal/</c> are one, and the text rules hold there too. Skipped folders are not walked.
    /// </summary>
    public static IEnumerable<string> Files() => Files(Root);

    private static IEnumerable<string> Files(string folder) => Directory.EnumerateFiles(folder).Concat(
        Directory.EnumerateDirectories(folder)
            .Where(static d => Path.GetFileName(d) is var name
                && name is not ("bin" or "obj" or ".git" or "artifacts" or ".vs" or "TestResults" or "node_modules")
                && (name == "internal" || !Path.Exists(Path.Combine(d, ".git"))))
            .SelectMany(Files));
}
