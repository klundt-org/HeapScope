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

namespace HeapScope.Analysis;

/// <summary>A set of addresses as sorted ranges that neither touch nor overlap, so each byte is in it once.</summary>
internal sealed class AddressRanges
{
    public static AddressRanges Empty { get; } = new([]);

    private readonly List<(ulong Start, ulong End)> _ranges;

    private AddressRanges(List<(ulong Start, ulong End)> ranges) => _ranges = ranges;

    /// <summary>The ranges in the set.</summary>
    public int Count => _ranges.Count;

    /// <summary>The bytes in the set.</summary>
    public long Bytes
    {
        get
        {
            var bytes = 0UL;
            foreach (var (start, end) in _ranges)
            {
                bytes += end - start;
            }

            return bytes > long.MaxValue ? long.MaxValue : (long)bytes;
        }
    }

    /// <summary>The <paramref name="count"/> largest ranges, largest first.</summary>
    public IReadOnlyList<(ulong Start, ulong Length)> Largest(int count) => [.. _ranges.Select(static r => (r.Start, Length: r.End - r.Start)).OrderByDescending(static r => r.Length).Take(count)];

    /// <summary>The set of every byte in <paramref name="ranges"/>; an empty or reversed range (a damaged dump) adds nothing.</summary>
    public static AddressRanges Of(IEnumerable<(ulong Start, ulong End)> ranges)
    {
        var merged = new List<(ulong Start, ulong End)>();
        foreach (var range in ranges.Where(static r => r.End > r.Start).Order())
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return new AddressRanges(merged);
    }

    public AddressRanges Union(AddressRanges other) => Of(_ranges.Concat(other._ranges));

    public AddressRanges Intersect(AddressRanges other)
    {
        var both = new List<(ulong Start, ulong End)>();
        int i = 0, j = 0;
        while (i < _ranges.Count && j < other._ranges.Count)
        {
            var (a, b) = (_ranges[i], other._ranges[j]);
            var (start, end) = (Math.Max(a.Start, b.Start), Math.Min(a.End, b.End));
            if (end > start)
            {
                both.Add((start, end));
            }

            if (a.End < b.End)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return new AddressRanges(both);
    }

    public AddressRanges Except(AddressRanges other)
    {
        var left = new List<(ulong Start, ulong End)>();
        var j = 0;
        foreach (var (start, end) in _ranges)
        {
            var from = start;
            while (j < other._ranges.Count && other._ranges[j].End <= from)
            {
                j++;
            }

            for (var k = j; k < other._ranges.Count && other._ranges[k].Start < end; k++)
            {
                if (other._ranges[k].Start > from)
                {
                    left.Add((from, other._ranges[k].Start));
                }

                from = Math.Max(from, other._ranges[k].End);
            }

            if (from < end)
            {
                left.Add((from, end));
            }
        }

        return new AddressRanges(left);
    }
}
