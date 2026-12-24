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

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace HeapScope.UI.Tests;

/// <summary>The app's tab style: a selected tab is one weight up, so its text is wider than before it was selected.</summary>
public sealed class TabTests(UiSession ui)
{
    // Sprint 5.4: since Avalonia 12.2 a tab in the app could keep the width of its unselected text, which cut off its last letter. That was
    // seen only in the running app (build/screenshots.sh shows it), never in a test window. This proves the fix's own rule: every tab
    // takes the room of its selected weight, so no tab needs to grow and none moves.
    [Fact]
    public async Task A_selected_tab_shows_its_whole_text()
    {
        await ui.RunAsync(() =>
        {
            var tabs = new TabControl();
            foreach (var header in new[] { "Snapshot", "Compare", "Inspections", "Retainers" })
            {
                tabs.Items.Add(new TabItem { Header = header });
            }

            var window = new Window { Width = 600, Height = 200, Content = tabs };
            window.Show();
            Render(window);
            var before = Lefts(tabs);
            for (var i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                Render(window);
                foreach (var text in tabs.GetVisualDescendants().OfType<TabItem>().Select(Text))
                {
                    var whole = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
                    whole.Measure(Size.Infinity);
                    text.Bounds.Width.ShouldBeGreaterThanOrEqualTo(whole.DesiredSize.Width - 0.01, $"\"{text.Text}\" ({text.FontWeight}) with tab {i} selected");
                }

                Lefts(tabs).ShouldBe(before, "choosing a tab must not move the others");
            }

            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task A_screen_reader_hears_a_tab_by_its_header()
    {
        await ui.RunAsync(() =>
        {
            var tabs = new TabControl { Items = { new TabItem { Header = "Snapshot", Content = new UserControl() }, new TabItem { Header = "Compare", Content = new UserControl() } } };
            var window = new Window { Width = 600, Height = 200, Content = tabs };
            window.Show();
            Render(window);
            tabs.GetVisualDescendants().OfType<TabItem>().Select(static t => ControlAutomationPeer.CreatePeerForElement(t).GetName()).ShouldBe(["Snapshot", "Compare"]);
            window.Close();
            return Task.CompletedTask;
        });
    }

    private static TextBlock Text(TabItem tab) => tab.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == (string?)tab.Header && t.IsVisible && t.Opacity > 0);

    private static double[] Lefts(TabControl tabs) => [.. tabs.GetVisualDescendants().OfType<TabItem>().Select(t => Math.Round(t.Bounds.X, 2))];

    private static void Render(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame()?.Dispose();
        Dispatcher.UIThread.RunJobs();
    }
}
