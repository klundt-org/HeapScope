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

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>The names of the methods runtime async calls wait in (sprint 5.2), as ClrMD gives them for .NET 11.</summary>
public sealed class SuspendedMethodsTests
{
    [Theory]
    [InlineData("App.Jobs", "WaitAsync", "App.Jobs.WaitAsync")]
    [InlineData("App.Outer+Inner", "GetAsync", "App.Outer+Inner.GetAsync")]
    [InlineData("App.Repo<System.Int32>", "GetAsync", "App.Repo<System.Int32>.GetAsync")]
    [InlineData("App.Repo<System.__Canon>", "GetAsync", "App.Repo<T>.GetAsync")]
    [InlineData("App.Repo<System.__Canon>+In", "GetAsync[[System.Int32, System.Private.CoreLib]]", "App.Repo<T>+In.GetAsync")]
    [InlineData("App.Jobs+<>c", "<Run>b__0_3", "App.Jobs+<>c.<Run>b__0_3")]
    public void A_method_is_named_as_a_compiler_state_machine_is(string type, string method, string name) =>
        SuspendedMethods.NameOf(type, method).ShouldBe(name);
}
