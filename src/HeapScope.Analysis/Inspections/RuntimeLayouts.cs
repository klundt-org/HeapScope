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

namespace HeapScope.Analysis.Inspections;

/// <summary>
/// The runtime's private field names the inspections read, in one table: when a runtime
/// renames one, it changes here. A field missing from a dump reads as unknown, never as zero.
/// </summary>
internal static class RuntimeLayouts
{
    /// <summary><c>System.Delegate</c> and <c>System.MulticastDelegate</c>.</summary>
    public static class Delegates
    {
        public const string Target = "_target";
        public const string MethodPtrAux = "_methodPtrAux";
        public const string InvocationList = "_invocationList";
        public const string InvocationCount = "_invocationCount";

        /// <summary>.NET 11's one field for the invocation list and for what .NET 10 kept in others (a cached method, a collectible assembly's allocator).</summary>
        public const string HelperObject = "_helperObject";

        /// <summary>.NET 11's count of the invocation list; a method or a marker for a single delegate.</summary>
        public const string ExtraData = "_extraData";

        /// <summary>The type of .NET 11's invocation list, an array of structs with one delegate each; any other helper object is no list.</summary>
        public const string WrapperArray = "System.Delegate+Wrapper[]";
    }

    /// <summary><c>List</c>, <c>Queue</c>, <c>Stack</c>, <c>Dictionary</c> and <c>HashSet</c> of System.Collections.Generic.</summary>
    public static class Collections
    {
        public const string Size = "_size";
        public const string Count = "_count";
        public const string FreeCount = "_freeCount";
        public const string Items = "_items";
        public const string Array = "_array";
        public const string Entries = "_entries";
        public const string Buckets = "_buckets";
    }

    /// <summary><c>System.Threading.TimerQueueTimer</c> and <c>System.Timers.Timer</c>.</summary>
    public static class Timers
    {
        public const string Canceled = "_canceled";
        public const string DueTime = "_dueTime";
        public const string Period = "_period";
        public const string TimerCallback = "_timerCallback";
        public const string State = "_state";
        public const string OnIntervalElapsed = "_onIntervalElapsed";
    }

    /// <summary><c>System.Net.Http.HttpClient</c> (its base, <c>HttpMessageInvoker</c>).</summary>
    public static class HttpClients
    {
        public const string DisposeHandler = "_disposeHandler";
        public const string Handler = "_handler";
    }

    /// <summary>Microsoft.Extensions.DependencyInjection's <c>ServiceProviderEngineScope</c>.</summary>
    public static class ServiceScopes
    {
        public const string IsRootScope = "<IsRootScope>k__BackingField";
        public const string Disposed = "_disposed";
    }

    /// <summary><c>System.Threading.Tasks.Task</c>.</summary>
    public static class Tasks
    {
        public const string StateFlags = "m_stateFlags";
    }

    /// <summary>
    /// WPF's own holders of the WPF leak detectors, read in .NET 10's WPF: the types and the fields that keep a leaked object.
    /// </summary>
    public static class Wpf
    {
        /// <summary>WPF's base library: a process whose snapshot has no object from it did not load WPF.</summary>
        public const string BaseModule = "WindowsBase.dll";

        /// <summary>A binding's watch of a source property without change notification, kept by the property descriptor's handler table.</summary>
        public const string ValueChangedRecord = "MS.Internal.Data.ValueChangedEventManager+ValueChangedRecord";
        public const string RecordSource = "_source";
        public const string RecordDescriptor = "_pd";
        public const string DescriptorHandlers = "_valueChangedHandlers";

        /// <summary>The binding engine's view of a bound collection, kept by its view table.</summary>
        public const string ViewRecord = "MS.Internal.Data.ViewRecord";
        public const string RecordView = "_view";
        public const string ViewSourceCollection = "_sourceCollection";
        public const string CollectionChanged = "System.Collections.Specialized.INotifyCollectionChanged";

        /// <summary>A dependency property descriptor's value-changed handlers for one element, kept by the descriptor's table.</summary>
        public const string PropertyChangeTracker = "MS.Internal.ComponentModel.PropertyChangeTracker";
        public const string TrackerHandlers = "Changed";
        public const string TrackerElement = "_object";
    }
}
