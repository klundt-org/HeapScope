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

using HeapScope.Application.Snapshots;

namespace HeapScope.Architecture.Tests;

public class TextRulesTests
{
    private const char EnDash = (char)0x2013;
    private const char EmDash = (char)0x2014;

    private static readonly string[] s_extensions =
        [".cs", ".md", ".xaml", ".axaml", ".csproj", ".props", ".targets", ".json", ".ps1", ".yml", ".html", ".css", ".js", ".svg", ".editorconfig", ".gitignore"];

    [Fact]
    public void No_em_or_en_dashes_in_repository_text()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.Root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoPaths.Root, file);
            if (IsIgnored(relative) || !IsText(file))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (text.Contains(EnDash, StringComparison.Ordinal) || text.Contains(EmDash, StringComparison.Ordinal))
            {
                offenders.Add(relative);
            }
        }

        offenders.ShouldBeEmpty();
    }

    // HeapScope's data folders are named in one place, so one setting (HEAPSCOPE_DATA_FOLDER, --data-folder) moves them
    // all, and tests never write into the user's profile (sprint 3.8).
    [Fact]
    public void Only_HeapScopeFolders_names_the_local_application_data_folder()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)) && Path.GetFileName(f) != "HeapScopeFolders.cs")
            .Where(f => File.ReadAllText(f).Contains("SpecialFolder.LocalApplicationData", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // Peer review 4.5: a program named without its path is looked for in the current folder, where a planted one may lie.
    [Fact]
    public void Programs_are_started_by_their_full_paths() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"((ProcessStartInfo|Process\.Start)\(\s*|(?<!string )FileName\s*=\s*)""[^""/\\]+"""))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ShouldBeEmpty();

    // Peer review 4.5 M8: an event of the application layer is raised through SafeEvents, so a listener that throws cannot end the app.
    [Fact]
    public void Application_events_are_raised_safely() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "HeapScope.Application"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)) && Path.GetFileName(f) != "SampleProcessStarter.cs")
            .Where(f => File.ReadAllText(f).Contains("?.Invoke(this", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ShouldBeEmpty();

    // One path rule (sprint 3.12, B3 and the review's M3): no file but PathIdentity.cs decides by system how paths compare, so
    // the rule cannot drift apart in copies (DacLocator kept one, ProcessDiscovery ignored case everywhere).
    [Fact]
    public void Only_PathIdentity_decides_by_system_how_paths_compare()
    {
        var copy = new System.Text.RegularExpressions.Regex(@"Is(Windows|MacOS|Linux)\(\)\s*\?\s*String(Comparer|Comparison)\.");
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)) && Path.GetFileName(f) != "PathIdentity.cs")
            .Where(f => copy.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // Tests make snapshot sessions only through TestSessions, which never reads the machine's free memory (sprint 3.12):
    // a busy machine made opens ask the low memory question first and failed tests that pass alone.
    [Fact]
    public void Tests_make_snapshot_sessions_only_through_TestSessions()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)) && Path.GetFileName(f) != "TestSessions.cs")
            .Where(f => File.ReadAllText(f).Contains("new " + nameof(SnapshotSession) + "(", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // Avalonia's DataGrid makes a column binding without a mode two-way, even in a read-only grid: each formatted number was
    // written back to its source and threw twice per cell, on the UI thread, while rows were built (sprint 3.12, a trace of
    // the smoke run). Every text column binds one way.
    [Fact]
    public void Every_grid_text_column_binds_one_way()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*.axaml", SearchOption.AllDirectories)
                     .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f))))
        {
            foreach (System.Text.RegularExpressions.Match column in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"<DataGridTextColumn(?=[\s/>])[^>]*>"))
            {
                if (!column.Value.Contains("Mode=OneWay", StringComparison.Ordinal))
                {
                    offenders.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: {column.Value}");
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    // The worker reads only caches signed with the user's key (ADR-036): "no signing" is for tools and tests that read
    // caches they wrote themselves, never for the worker (3.7 review M11).
    [Fact]
    public void The_worker_never_reads_or_writes_index_caches_unsigned()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "HeapScope.Worker"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)))
            .Where(f => File.ReadAllText(f).Contains("IndexCacheSigner.None", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // Every source file we own starts with the license header of docs/licensing/SOURCE-HEADER.txt, in its own comment
    // syntax (LICENSE, ADDITIONAL-TERMS.md). Vendored code (a ThirdParty project or folder) keeps its own header.
    [Fact]
    public void Every_source_file_starts_with_the_license_header()
    {
        var header = HeaderLines(File.ReadLines(Path.Combine(RepoPaths.Root, "docs", "licensing", "SOURCE-HEADER.txt")));
        header.ShouldContain("Copyright (C) 2026 Ray Klundt");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.Root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoPaths.Root, file);
            if (IsIgnored(relative) || relative.Split(Path.DirectorySeparatorChar).Any(p => p.Contains("ThirdParty", StringComparison.Ordinal))
                || Path.GetExtension(file) is not (".cs" or ".xaml" or ".axaml" or ".ps1"))
            {
                continue;
            }

            var lines = File.ReadLines(file).Where(l => !l.StartsWith("<?xml", StringComparison.Ordinal)).Take(header.Count * 2);
            var top = HeaderLines(lines).Take(header.Count);
            if (!top.SequenceEqual(header, StringComparer.Ordinal))
            {
                offenders.Add(relative);
            }
        }

        offenders.ShouldBeEmpty();
    }

    // The non-empty text of a comment block, without its comment markers.
    private static List<string> HeaderLines(IEnumerable<string> lines) =>
        [.. lines
            .Select(l => l.Trim())
            .Select(l => l switch
            {
                _ when l.StartsWith("//", StringComparison.Ordinal) => l[2..],
                _ when l.StartsWith("<!--", StringComparison.Ordinal) || l.StartsWith("/*", StringComparison.Ordinal) => l[(l.StartsWith('<') ? 4 : 2)..],
                _ when l.StartsWith("-->", StringComparison.Ordinal) || l.StartsWith("*/", StringComparison.Ordinal) => string.Empty,
                _ when l.StartsWith('*') || l.StartsWith('#') => l[1..],
                _ => l,
            })
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)];

    private static bool IsText(string file) =>
        s_extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
        || s_extensions.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase);

    // Peer review 4.5 H14: one place to get help, HeapScope's issues (HelpLinks); no text sends the user to a support that does not exist.
    [Fact]
    public void No_text_sends_the_user_to_a_support_that_does_not_exist() =>
        Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src"), "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
            .Where(f => !IsIgnored(Path.GetRelativePath(RepoPaths.Root, f)) && !f.Contains("ThirdParty", StringComparison.Ordinal))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"""[^""\n]*\b(to|ask for|for a|contact|from) support\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(f => Path.GetRelativePath(RepoPaths.Root, f))
            .ShouldBeEmpty();

    // H14: the issue forms ask for the details and keep dumps out; a blank issue is not offered, a security problem goes private.
    [Fact]
    public void The_issue_forms_ask_for_the_details_and_keep_dumps_out()
    {
        var folder = Path.Combine(RepoPaths.Root, ".github", "ISSUE_TEMPLATE");
        foreach (var form in new[] { "bug.yml", "wrong-result.yml" })
        {
            var text = File.ReadAllText(Path.Combine(folder, form));
            text.ShouldContain("Never attach a memory dump", customMessage: form);
            text.ShouldContain("Copy details", customMessage: form);
            text.ShouldContain("An issue is public", customMessage: form + " (sprint 4.8 review H4)");
            text.ShouldContain("never a whole log", customMessage: form);
        }

        File.ReadAllText(Path.Combine(RepoPaths.Root, "SUPPORT.md")).ShouldContain("**Issues are public**");

        var config = File.ReadAllText(Path.Combine(folder, "config.yml"));
        config.ShouldContain("blank_issues_enabled: false");
        config.ShouldContain("security/policy");
        File.ReadAllText(Path.Combine(RepoPaths.Root, "README.md")).ShouldContain("(SUPPORT.md)");
        File.ReadAllText(Path.Combine(RepoPaths.Root, "SUPPORT.md")).ShouldContain(HeapScope.Contracts.HelpLinks.Issues);
    }

    private static bool IsIgnored(string relative)
    {
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(p => p is "bin" or "obj" or ".git" or "artifacts" or ".vs" or "TestResults");
    }
}
