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


// Brings the versions THIRD-PARTY-NOTICES.md and docs/ARCHITECTURE.md (section 14) give to the ones the repository restores
// (sprint 5.2): the shipped programs' lock files, and Directory.Packages.props. For a package update, Dependabot's above all,
// which changes versions and leaves the notices behind. It changes versions only: a new package, a package no longer
// shipped or a changed license is for a person, and the architecture test ThirdPartyNoticesTests says what is left.
//
// Usage: dotnet run build/update-notices.cs

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var repository = Path.GetFullPath(Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? ".", ".."));

// Shipped first: a lock file has the version resolved, Directory.Packages.props the one asked for (and the test packages).
var versions = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
foreach (var program in new[] { "UI", "Cli", "Worker", "Sample" })
{
    using var lockFile = JsonDocument.Parse(File.ReadAllText(Path.Combine(repository, "src", $"HeapScope.{program}", "packages.lock.json")));
    foreach (var package in lockFile.RootElement.GetProperty("dependencies").EnumerateObject().SelectMany(static t => t.Value.EnumerateObject()))
    {
        if (package.Value.TryGetProperty("resolved", out var resolved))
        {
            (versions.TryGetValue(package.Name, out var known) ? known : versions[package.Name] = new SortedSet<string>(StringComparer.Ordinal)).Add(resolved.GetString()!);
        }
    }
}

foreach (var package in XDocument.Load(Path.Combine(repository, "Directory.Packages.props")).Descendants("PackageVersion"))
{
    versions.TryAdd(package.Attribute("Include")!.Value, new SortedSet<string>(StringComparer.Ordinal) { package.Attribute("Version")!.Value });
}

var left = 0;
foreach (var file in new[] { "THIRD-PARTY-NOTICES.md", Path.Combine("docs", "ARCHITECTURE.md") })
{
    var path = Path.Combine(repository, file);
    var before = File.ReadAllText(path);
    var lines = before.Split('\n');
    for (var i = 0; i < lines.Length; i++)
    {
        lines[i] = Mentions(Row(lines[i], file, i + 1));
    }

    var after = string.Join('\n', lines);
    if (after == before)
    {
        Console.WriteLine($"{file}: up to date");
        continue;
    }

    File.WriteAllText(path, after);
    Console.WriteLine($"{file}: updated");
}

Console.WriteLine(left == 0 ? "Check the change, and a package's license when it is a new major version." : $"{left} rows need a person.");
return left == 0 ? 0 : 1;

// "| Name, Name (note) | 1.2.3 | ...": one version for every name, or one per name in order.
string Row(string line, string file, int number)
{
    var row = Regex.Match(line, @"^\| (?<names>[^|]+) \| (?<versions>\d+\.\d+[\w.]*(, \d+\.\d+[\w.]*)*) \|");
    if (!row.Success)
    {
        return line;
    }

    var names = Regex.Matches(Regex.Replace(row.Groups["names"].Value, @"\([^)]*\)", ""), @"[A-Za-z]\w*(\.\w+)*(\.\*)?").Select(static m => m.Value).ToList();
    var found = names.Select(Versions).Where(static v => v.Count > 0).ToList();
    var given = row.Groups["versions"].Value.Split(", ");
    var all = found.SelectMany(static v => v).Distinct(StringComparer.Ordinal).ToList();
    if (found.Count == 0)
    {
        return line;
    }

    var now = given.Length == 1 && all.Count == 1 ? all
        : given.Length == found.Count && found.All(static v => v.Count == 1) ? found.Select(static v => v.Min!).ToList()
        : null;
    if (now is null)
    {
        if (!given.Order(StringComparer.Ordinal).SequenceEqual(all.Order(StringComparer.Ordinal)))
        {
            left++;
            Console.WriteLine($"{file}({number}): {row.Groups["names"].Value} gives {string.Join(", ", given)}; restored: {string.Join(", ", all)}");
        }

        return line;
    }

    var at = row.Groups["versions"];
    return line[..at.Index] + string.Join(", ", now) + line[(at.Index + at.Length)..];
}

// "Avalonia.Fonts.Inter 12.2.0" in a sentence, "licenses/Avalonia.Fonts.Inter.12.2.0/" in a path.
string Mentions(string line) => Regex.Replace(line, @"(?<![\w.])(?<name>[A-Za-z]\w*(\.[A-Za-z]\w*)+)(?<between>[ .])(?<version>\d+\.\d+\.\d+(\.\d+)?)\b", m =>
    versions.TryGetValue(m.Groups["name"].Value, out var known) && known.Count == 1 ? m.Groups["name"].Value + m.Groups["between"].Value + known.Min : m.Value);

SortedSet<string> Versions(string name) => name.EndsWith(".*", StringComparison.Ordinal)
    ? new SortedSet<string>(versions.Where(v => v.Key.StartsWith(name[..^1], StringComparison.Ordinal)).SelectMany(static v => v.Value), StringComparer.Ordinal)
    : versions.GetValueOrDefault(name) ?? new SortedSet<string>(StringComparer.Ordinal);
