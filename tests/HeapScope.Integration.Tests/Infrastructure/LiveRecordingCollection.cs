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

namespace HeapScope.Integration.Tests.Infrastructure;

/// <summary>
/// Tests that wait for a live recording to start run alone within this assembly, after the others (sprint 5.1). A recording's
/// start is a request to the target answered within 30 s; in CI such starts gave up while the test process was busy with the tests
/// beside it, and the run went on without its allocations (seen in RecordedRun, the churn test and LiveWorkflowTests). The load
/// reproduction (<see cref="LoadedStartTests"/>) failed only with the load inside the process that asks, never with it outside:
/// most likely the asking side, not proven, and running alone helps either way. Unlike <c>HeavyTestsCollection</c> they stay in
/// the light tier, so Linux runs them too.
/// </summary>
[CollectionDefinition(nameof(LiveRecordingCollection), DisableParallelization = true)]
public sealed class LiveRecordingCollection;
