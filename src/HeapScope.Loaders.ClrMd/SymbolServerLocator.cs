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

using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd;

/// <summary>
/// ClrMD's own locator, which downloads from Microsoft's symbol server, with every request reported: what was asked for and what came of
/// it (ADR-017: a download is a privacy-relevant event). ClrMD answers null both for a file the server does not have and for a
/// server it could not reach, and says which only in its trace, so the trace is read here.
/// </summary>
/// <param name="dumpPath">The dump, which ClrMD needs to make its locator.</param>
/// <param name="folder">The folder downloads go to.</param>
/// <param name="note">Told each request, for the log; null for none.</param>
internal sealed partial class SymbolServerLocator(string dumpPath, string folder, Action<string>? note) : IFileLocator
{
    private const string TracePrefix = "ClrMD symbol request";

    // The trace is the process's own, so one request at a time listens to it.
    private static readonly Lock s_gate = new();

    private IFileLocator? _locator;

    /// <summary>Why the last request that gave nothing failed, such as a network that is down; null when the server answered that it has no such file.</summary>
    public string? Failure { get; private set; }

    public string? FindPEImage(string fileName, int buildTimeStamp, int imageSize, bool checkProperties) =>
        Ask(locator => locator.FindPEImage(fileName, buildTimeStamp, imageSize, checkProperties));

    public string? FindPEImage(string fileName, SymbolProperties archivedUnder, ImmutableArray<byte> buildIdOrUUID, OSPlatform originalPlatform, bool checkProperties) =>
        Ask(locator => locator.FindPEImage(fileName, archivedUnder, buildIdOrUUID, originalPlatform, checkProperties));

    /// <summary>
    /// What a line of ClrMD's trace says: the outcome for the log, and the failure when the server did not answer whether it has the file.
    /// </summary>
    internal static (string Outcome, string? Failure) Read(string line)
    {
        const string returned = " returned ";
        const string failed = " failed: ";
        var end = line.IndexOf('\n', StringComparison.Ordinal);
        var first = (end < 0 ? line : line[..end]).TrimEnd('\r');
        if (first.IndexOf(failed, StringComparison.Ordinal) is >= 0 and var at)
        {
            // The innermost exception says what went wrong; the outer ones only that something did.
            var inner = line.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("---> ", StringComparison.Ordinal));
            var why = inner is null ? first[(at + failed.Length)..] : inner["---> ".Length..];
            var reason = ExceptionType().Replace(why, string.Empty);
            return (first[..at] + failed + reason, reason);
        }

        if (first.LastIndexOf(returned, StringComparison.Ordinal) is >= 0 and var status)
        {
            var answer = first[(status + returned.Length)..].Trim();
            return (first, answer is "OK" or "NotFound" ? null : $"the server answered {answer}");
        }

        return (first, null);
    }

    // "System.Net.Sockets.SocketException (11001): ", which tells a user nothing.
    [GeneratedRegex(@"^[\w.+]+Exception( \([^)]*\))?: ", RegexOptions.CultureInvariant)]
    private static partial Regex ExceptionType();

    private string? Ask(Func<IFileLocator, string?> find)
    {
        lock (s_gate)
        {
            _locator ??= Create();
            using var listener = new Listener();
            Trace.Listeners.Add(listener);
            string? found;
            try
            {
                found = find(_locator);
            }
            finally
            {
                Trace.Listeners.Remove(listener);
            }

            Failure = null;
            foreach (var line in listener.Lines)
            {
                var (outcome, failure) = Read(line);
                Failure = failure ?? (found is null && outcome.EndsWith(" returned OK", StringComparison.Ordinal) ? "Microsoft sent the file, but it could not be saved in " + folder : Failure);
                note?.Invoke("Asked Microsoft's symbol server: " + outcome);
            }

            return found;
        }
    }

    // ClrMD makes its locator only inside a data target.
    private IFileLocator Create()
    {
        using var target = DataTarget.LoadDump(dumpPath, new DataTargetOptions { SymbolCachePath = folder, TraceSymbolRequests = true, SkipRuntimeEnumeration = true });
        return target.FileLocator ?? LocalOnlyFileLocator.Instance;
    }

    private sealed class Listener : TraceListener
    {
        private readonly StringBuilder _pending = new();
        private readonly List<string> _lines = [];

        // Every other library's trace lines pass by.
        public IEnumerable<string> Lines => _lines.Where(l => l.StartsWith(TracePrefix, StringComparison.Ordinal));

        public override void Write(string? message) => _pending.Append(message);

        public override void WriteLine(string? message)
        {
            _lines.Add(_pending.Append(message).ToString());
            _pending.Clear();
        }
    }
}
