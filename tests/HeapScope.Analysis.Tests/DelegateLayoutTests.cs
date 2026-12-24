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

using HeapScope.Analysis.Inspections;
using HeapScope.Core;

namespace HeapScope.Analysis.Tests;

/// <summary>
/// A delegate's targets read the same from both layouts (sprint 5.2): .NET 8 to 10 keep the invocation list in a field of its
/// own, .NET 11 in one it shares with other things, as an array of structs.
/// </summary>
public sealed class DelegateLayoutTests
{
    private const ulong Handler = 0x1000, List = 0x2000, First = 0x3000, Second = 0x3100, One = 0x4000, Two = 0x4100, Spare = 0x3200, Three = 0x4200;

    private readonly FieldTable _reader = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_multicast_delegate_gives_each_subscriber_and_no_more_than_its_count(bool net11)
    {
        Multicast(net11, count: 2);

        Fields.IsMulticast(_reader, Handler).ShouldBeTrue();
        Fields.InvocationCount(_reader, Handler).ShouldBe(2);
        Fields.DelegateTargets(_reader, Handler, 100, Ct).ShouldBe([(One, "App.One"), (Two, "App.Two")]);
        Fields.DelegateTargets(_reader, Handler, 1, Ct).ShouldBe([(One, "App.One")]);
    }

    // The shared field also holds a cached method, or a collectible assembly's allocator: such a delegate is a single one.
    [Theory]
    [InlineData("System.Reflection.RuntimeMethodInfo")]
    [InlineData("System.Reflection.LoaderAllocator")]
    [InlineData("System.Object[]")]
    [InlineData(null)]
    public void Another_helper_object_is_no_invocation_list(string? helper)
    {
        _reader.Values[(Handler, "_helperObject")] = helper is null ? ObjectValue.Null : Reference(List, helper);
        _reader.Values[(Handler, "_extraData")] = new ObjectValue(ObjectValueKind.Pointer) { Unsigned = 0x7ff0_1234 };
        _reader.Values[(Handler, "_target")] = Reference(One, "App.One");

        Fields.IsMulticast(_reader, Handler).ShouldBeFalse();
        Fields.InvocationList(_reader, Handler).ShouldBe(ObjectValue.Null);
        Fields.DelegateTargets(_reader, Handler, 100, Ct).ShouldBe([(One, "App.One")]);
    }

    [Fact]
    public void A_delegate_of_neither_layout_has_an_unknown_list_not_an_empty_one()
    {
        var seen = new DelegateLayouts();

        Fields.IsUnread(Fields.InvocationList(_reader, Handler, seen)).ShouldBeTrue();

        (seen.ByList, seen.ByHelper, seen.Unread).ShouldBe((0, 0, 1));
    }

    // A damaged or cut dump: the field is there and points at no object. A multicast delegate's own target is itself, so taking it
    // for a single one would make its subscribers a static method.
    [Theory]
    [InlineData("_invocationList")]
    [InlineData("_helperObject")]
    public void A_list_that_is_no_object_of_the_dump_is_unread_in_both_layouts(string field)
    {
        _reader.Values[(Handler, field)] = new ObjectValue(ObjectValueKind.Invalid) { Address = List };

        Fields.IsUnread(Fields.InvocationList(_reader, Handler)).ShouldBeTrue();
        Fields.IsMulticast(_reader, Handler).ShouldBeFalse();
    }

    private void Multicast(bool net11, int count)
    {
        _reader.Values[(First, "_target")] = Reference(One, "App.One");
        _reader.Values[(Second, "_target")] = Reference(Two, "App.Two");
        _reader.Values[(Spare, "_target")] = Reference(Three, "App.Three");

        // The slot past the count holds a live delegate: a longer delegate made from this one shares its array.
        ObjectValue[] handlers = [Reference(First, "System.EventHandler"), Reference(Second, "System.EventHandler"), Reference(Spare, "System.EventHandler"), ObjectValue.Null];
        _reader.Elements = [.. handlers.Select((h, i) => net11
            ? new ObjectField($"[{i}]", "System.Delegate+Wrapper", new ObjectValue(ObjectValueKind.Struct), [new ObjectField("Value", "System.Delegate", h, [])])
            : new ObjectField($"[{i}]", "System.Object", h, []))];
        _reader.Values[(Handler, net11 ? "_helperObject" : "_invocationList")] = new ObjectValue(ObjectValueKind.Array) { Address = List, TypeName = net11 ? "System.Delegate+Wrapper[]" : "System.Object[]" };
        _reader.Values[(Handler, net11 ? "_extraData" : "_invocationCount")] = new ObjectValue(ObjectValueKind.Pointer) { Unsigned = (ulong)count };
    }

    private static ObjectValue Reference(ulong address, string type) => new(ObjectValueKind.Reference) { Address = address, TypeName = type };

    private sealed class FieldTable : IObjectReader
    {
        public Dictionary<(ulong Address, string Path), ObjectValue> Values { get; } = [];

        public ObjectField[] Elements { get; set; } = [];

        public IReadOnlyList<ObjectField> ReadFields(ulong address, int maxElements, int maxText, CancellationToken cancellationToken) =>
            address == List ? [.. Elements.Take(maxElements)] : [];

        public ObjectValue? ReadField(ulong address, string path, int maxText = 1000) => Values.GetValueOrDefault((address, path));

        public string? ReadString(ulong address, int maxLength) => null;

        public void ReadStrings(IReadOnlyList<ulong> addresses, int maxLength, Action<int, string?> onEach, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void ReadStringPieces(IReadOnlyList<ulong> addresses, StringPieceHandler onPiece, CancellationToken cancellationToken) => throw new NotSupportedException();

        public IReadOnlyDictionary<ulong, string> ReadReferencePaths(ulong address, int maxElements, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
