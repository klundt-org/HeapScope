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

using HeapScope.Core;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd;

/// <summary>
/// The methods suspended runtime async calls resume in (.NET 11). The runtime keeps a suspended call as a
/// continuation object whose type is named by its layout (<c>Continuation_16_0_2</c>), not by its method. Its
/// <c>ResumeInfo</c> points at a native structure of the method's code, one per await, whose <c>DiagnosticIP</c> is an
/// address inside the method: the runtime puts it there for debuggers.
/// </summary>
internal sealed class SuspendedMethods
{
    private readonly DataTarget _target;
    private readonly ClrRuntime _runtime;
    private readonly int? _instructionPointer;

    // One entry per await, not per call: a million calls waiting at one await resolve its method once.
    private readonly Dictionary<ulong, (SuspendedMethod? Method, string? Unread)> _methods = [];

    public SuspendedMethods(DataTarget target, ClrRuntime runtime)
    {
        _target = target;
        _runtime = runtime;

        // From the dump's own metadata: a runtime that moves or renames the field reads as unknown, never as another method.
        _instructionPointer = runtime.BaseClassLibrary.GetTypeByName("System.Runtime.CompilerServices.ResumeInfo")?.GetFieldByName("DiagnosticIP")?.Offset;
    }

    /// <param name="unread">Why the method is not known, for the log: a layout HeapScope does not know, memory the dump lacks, or code no method owns.</param>
    public SuspendedMethod? Of(ClrObject continuation, out string? unread)
    {
        if (_instructionPointer is not { } offset)
        {
            unread = "with no ResumeInfo.DiagnosticIP in the runtime's metadata";
            return null;
        }

        if (continuation.Type?.GetFieldByName("ResumeInfo") is not { ElementType: ClrElementType.Pointer } field)
        {
            unread = "without a ResumeInfo pointer";
            return null;
        }

        var resumeInfo = field.Read<ulong>(continuation.Address, interior: false);
        if (resumeInfo == 0)
        {
            unread = "with a null ResumeInfo";
            return null;
        }

        if (!_methods.TryGetValue(resumeInfo, out var found))
        {
            _methods[resumeInfo] = found = Resolve(resumeInfo + (ulong)offset);
        }

        unread = found.Unread;
        return found.Method;
    }

    private (SuspendedMethod? Method, string? Unread) Resolve(ulong slot)
    {
        if (!_target.DataReader.ReadPointer(slot, out var address))
        {
            return (null, "whose resume info is not in the dump");
        }

        if (address == 0)
        {
            return (null, "whose resume info has no address");
        }

        return _runtime.GetMethodByInstructionPointer(address) switch
        {
            null => (null, "whose address is in no method"),
            { Name: { Length: > 0 } name, Type: { Name: { Length: > 0 } type } declaring } => (new SuspendedMethod(NameOf(type, name), declaring.Module?.Name), null),
            _ => (null, "in a method without a name"),
        };
    }

    /// <summary>
    /// <c>Type.Method</c> as for a compiler's state machine: without the method's own type arguments
    /// (<c>Get[[System.Int32, ...]]</c>), and with <c>T</c> for the runtime's stand-in for any reference type.
    /// </summary>
    internal static string NameOf(string type, string method)
    {
        var arguments = method.IndexOf("[[", StringComparison.Ordinal);
        return type.Replace("System.__Canon", "T", StringComparison.Ordinal) + "." + (arguments > 0 ? method[..arguments] : method);
    }
}
