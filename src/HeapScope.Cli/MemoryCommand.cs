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

using System.CommandLine;
using System.Globalization;
using HeapScope.Application.Presentation;
using HeapScope.Application.Snapshots;
using HeapScope.Contracts;

namespace HeapScope.Cli;

/// <summary>The <c>memory</c> command: what a dump's whole process used its memory for, heap and the rest.</summary>
internal static partial class CliCommands
{
    private static Command BuildMemoryCommand(Func<IServiceProvider> services)
    {
        var dump = new Argument<FileInfo>("dump") { Description = "Path of the full memory dump (.dmp)." };
        var baseline = new Option<FileInfo?>("--baseline") { Description = "An earlier dump of the same process: adds what each part grew by." };
        var format = FormatOption();
        var command = new Command("memory", "Show what the whole process used its memory for: objects, the rest of the heap, the runtime, thread stacks and everything else. Needs a full dump from Windows or Linux.");
        command.Arguments.Add(dump);
        command.Options.Add(baseline);
        command.Options.Add(format);
        command.Validators.Add(result =>
        {
            if (result.GetValue(baseline) is { } earlier && result.GetValue(dump) is { } current && PathIdentity.Comparer().Equals(earlier.FullName, current.FullName))
            {
                result.AddError("The baseline is the dump itself. Give an earlier dump.");
            }
        });
        command.SetAction((parseResult, ct) => RunAsync(parseResult, services, async context =>
        {
            var session = context.Get<SnapshotSession>();
            var progress = new StderrProgress(context.Error);
            ProcessMemoryResult? before = null;
            if (parseResult.GetValue(baseline) is { } earlier)
            {
                if (await OpenForQueryAsync(context, earlier, ct).ConfigureAwait(false) is not { } opened)
                {
                    return Failure;
                }

                before = await session.QueryProcessMemoryAsync(opened, progress, ct).ConfigureAwait(false);
                await WriteNotesAsync(context.Error, "Baseline", opened).ConfigureAwait(false);
            }

            if (await OpenForQueryAsync(context, parseResult.GetValue(dump)!, ct).ConfigureAwait(false) is not { } handle)
            {
                return Failure;
            }

            var memory = await session.QueryProcessMemoryAsync(handle, progress, ct).ConfigureAwait(false);
            progress.Stop();
            await WriteNotesAsync(context.Error, "Snapshot", handle).ConfigureAwait(false);
            if (before is not null && ProcessMemoryTexts.NotComparable(before, memory) is { } why)
            {
                await context.Error.WriteLineAsync("Warning: " + why).ConfigureAwait(false);
            }

            switch (parseResult.GetValue(format))
            {
                case "csv":
                    await WriteMemoryCsvAsync(context.Output, memory, before).ConfigureAwait(false);
                    break;
                case "json":
                    await WriteMemoryJsonAsync(context.Output, memory, before).ConfigureAwait(false);
                    break;
                default:
                    await WriteMemoryTableAsync(context.Output, memory, before).ConfigureAwait(false);
                    break;
            }

            return Success;
        }));
        return command;
    }

    internal static async Task WriteMemoryTableAsync(TextWriter output, ProcessMemoryResult memory, ProcessMemoryResult? before)
    {
        await output.WriteLineAsync($"{Mb(memory.TotalBytes)} in all. {ProcessMemoryTexts.Total(memory.MappedMemory)}").ConfigureAwait(false);
        await output.WriteLineAsync(ProcessMemoryTexts.Lead(memory, CultureInfo.InvariantCulture)).ConfigureAwait(false);
        await output.WriteLineAsync().ConfigureAwait(false);
        await output.WriteLineAsync($"{"Bytes",16} {"%",7}{(before is null ? string.Empty : $" {"Change",16}")}  Part").ConfigureAwait(false);
        foreach (var (part, bytes) in memory.Parts)
        {
            await output.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{bytes,16:N0} {Share(bytes, memory.TotalBytes),7:F2}{(before is null ? string.Empty : $" {(bytes - before.BytesOf(part)).ToString("+#,0;-#,0;0", CultureInfo.InvariantCulture),16}")}  {ProcessMemoryTexts.Name(part)}")).ConfigureAwait(false);
        }

        await output.WriteLineAsync().ConfigureAwait(false);
        if (before is not null)
        {
            await output.WriteLineAsync($"Change in all: {(memory.TotalBytes - before.TotalBytes).ToString("+#,0;-#,0;0", CultureInfo.InvariantCulture)} bytes").ConfigureAwait(false);
        }

        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Threads: {memory.Threads:N0}")).ConfigureAwait(false);
        await output.WriteLineAsync($"Mapped files, not counted above: {Mb(memory.FileBytes)}").ConfigureAwait(false);
        if (memory.UntouchedStackBytes > 0)
        {
            await output.WriteLineAsync($"Set aside for thread stacks and never used, not counted above: {Mb(memory.UntouchedStackBytes)}").ConfigureAwait(false);
        }

        if (memory.StacksNotSearched > 0)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"The stacks of {memory.StacksNotSearched:N0} threads may have used more than is counted: there were too many to search.")).ConfigureAwait(false);
        }

        if (memory.WorkingSetBytes is { } workingSet)
        {
            await output.WriteLineAsync($"In physical memory, files included: {Mb(workingSet)}{(memory.PeakWorkingSetBytes is { } peak ? $" (at most {Mb(peak)})" : string.Empty)}").ConfigureAwait(false);
        }
    }

    private static Task WriteMemoryCsvAsync(TextWriter output, ProcessMemoryResult memory, ProcessMemoryResult? before)
    {
        List<ResultColumn> columns =
        [
            new("Part", ResultColumnKind.Text, IsKey: true),
            new("Bytes", ResultColumnKind.Bytes),
            new("Percent", ResultColumnKind.Percent),
        ];
        if (before is not null)
        {
            columns.Add(new("BytesDelta", ResultColumnKind.SignedInteger));
        }

        List<IReadOnlyList<string?>> rows = [];
        foreach (var (part, bytes) in memory.Parts)
        {
            List<string?> cells = [part.ToString(), bytes.ToString(CultureInfo.InvariantCulture), Share(bytes, memory.TotalBytes).ToString("F2", CultureInfo.InvariantCulture)];
            if (before is not null)
            {
                cells.Add((bytes - before.BytesOf(part)).ToString(CultureInfo.InvariantCulture));
            }

            rows.Add(cells);
        }

        return WriteCsvAsync(output, columns, rows);
    }

    private static Task WriteMemoryJsonAsync(TextWriter output, ProcessMemoryResult memory, ProcessMemoryResult? before) =>
        WriteJsonAsync(output, new
        {
            memory.TotalBytes,
            TotalBytesDelta = memory.TotalBytes - before?.TotalBytes,
            Largest = memory.Lead.ToString(),
            memory.MappedMemory,
            Parts = memory.Parts.Select(p => new
            {
                Part = p.Part.ToString(),
                p.Bytes,
                Percent = Math.Round(Share(p.Bytes, memory.TotalBytes), 2),
                BytesDelta = p.Bytes - before?.BytesOf(p.Part),
            }),
            memory.Threads,
            memory.StacksNotSearched,
            memory.FileBytes,
            memory.UntouchedStackBytes,
            memory.WorkingSetBytes,
            memory.PeakWorkingSetBytes,
        });

    private static double Share(long bytes, long total) => total == 0 ? 0 : 100.0 * bytes / total;
}
