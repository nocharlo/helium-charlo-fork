using System;
using System.Collections.Generic;
using System.Linq;
using HeliumNavigator;

class NavigatorRefreshDecisionTests
{
    static int checks;

    static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    static void Main()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var current = new[] { second, first };
        var previous = new[] { first, second };
        Check(!NavigatorRefreshDecision.MembershipChanged(current, previous), "Reordering keeps the same membership");
        Check(NavigatorRefreshDecision.MembershipChanged(current, new[] { first }), "Added member changes membership");
        Check(NavigatorRefreshDecision.MembershipChanged(current, new[] { first, Guid.Empty }), "Replacement changes membership");
        Check(!NavigatorRefreshDecision.OrderChanged(previous.ToArray(), previous), "Stable native order does not change");
        Check(NavigatorRefreshDecision.OrderChanged(current, previous), "Same members in new order are detected");

        var now = new DateTime(2026, 12, 31, 12, 0, 0);
        var lastPlayed = now.AddDays(-7);
        var cutoff = NavigatorProjection.NextActivityChange(lastPlayed, now, true);
        Check(cutoff == now.AddTicks(1), "Seven-day cutoff includes the exact boundary");
        var source = new[] { new NavigatorSource { Id = first, LastActivity = lastPlayed } };
        Check(NavigatorProjection.Build(source, 8, _ => null, now)[0].Group == "Last 7 Days" &&
            NavigatorProjection.Build(source, 8, _ => null, cutoff)[0].Group == "Earlier This Month",
            "Activity rows move at the scheduled cutoff");
        var year = NavigatorProjection.NextActivityMonth(now);
        Check(year == new DateTime(2027, 1, 1) &&
            NavigatorProjection.Build(source, 8, _ => null, year)[0].Group == "2026" &&
            NavigatorProjection.Build(source, 9, _ => null, year)[0].Group == "December 2026",
            "Calendar rollover respects both grouping styles");
        Check(NavigatorProjection.NextActivityChange(now.AddDays(1), now, false) == now.AddDays(1) &&
            NavigatorProjection.NextActivityChange(lastPlayed, now, false) == DateTime.MaxValue &&
            NavigatorProjection.NextActivityChange(null, now, true) == DateTime.MaxValue,
            "Future play dates become eligible; expired sort-only and missing dates have no deadline");

        var baseline = new NavigatorViewSnapshot {
            SortOrder = "Name", SortDirection = "Ascending", Grouping = "None",
            PresetId = first, NavigatorGrouping = 0
        };
        var same = new NavigatorViewSnapshot {
            SortOrder = "Name", SortDirection = "Ascending", Grouping = "None",
            PresetId = first, NavigatorGrouping = 0
        };
        Check(!NavigatorRefreshDecision.ViewStateChanged(baseline, same),
            "Identical native state is stable");
        same.SortOrder = "PlayCount";
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Most Played sort field change is detected");
        same.SortOrder = "Name";
        same.SortDirection = "Descending";
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Recently Played direction change is detected");
        same.SortDirection = "Ascending";
        same.SortOrder = "UserScore";
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Rating sort field change is detected");
        same.SortOrder = "Name";
        same.Grouping = "CompletionStatus";
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Native grouping change is detected");
        same.Grouping = "None";
        same.CompletionStatusFilterActive = true;
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Completion status filter state is observable in diagnostics");
        same.CompletionStatusFilterActive = false;
        same.PresetId = second;
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Preset switch is detected with unchanged membership and order");
        same.PresetId = first;
        same.NavigatorGrouping = 1;
        Check(NavigatorRefreshDecision.ViewStateChanged(same, baseline),
            "Independent Navigator grouping change is detected");
        OrganizationSelection(first, second);

        var oldRows = new[] { new NavigatorProjectedRow {
            Id = first, Name = "Item", Key = "item", Group = "A", IconPath = "icon",
            IsInstalled = false, Favorite = false
        }, new NavigatorProjectedRow {
            Id = first, Name = "Item", Key = "item", Group = "B", IconPath = "icon"
        }};
        var visualRows = oldRows.Select(row => new NavigatorProjectedRow {
            Id = row.Id, Name = row.Name, Key = row.Key, Group = row.Group,
            IconPath = row.IconPath, IsInstalled = true, Favorite = true
        }).ToArray();
        Check(NavigatorRefreshDecision.ClassifyRows(oldRows, oldRows) == NavigatorRowChange.None,
            "Unrelated update skips rebuild");
        var oldGroup = new NavigatorGroupIdentity("category:old", "Old");
        var newGroup = new NavigatorGroupIdentity("category:new", "New");
        Check(NavigatorRefreshDecision.SelectedGroupMoved(first, oldGroup,
            new[] { new NavigatorProjectedRow { Id = first, GroupIdentity = newGroup } }),
            "Selected game moving to another group requests reveal");
        Check(!NavigatorRefreshDecision.SelectedGroupMoved(first, oldGroup,
            new[] { new NavigatorProjectedRow { Id = first, GroupIdentity = oldGroup },
                new NavigatorProjectedRow { Id = first, GroupIdentity = newGroup } }),
            "Existing selected occurrence prevents an unnecessary jump");
        Check(!NavigatorRefreshDecision.SelectedGroupMoved(first, oldGroup,
            new[] { new NavigatorProjectedRow { Id = second, GroupIdentity = newGroup } }),
            "Filtered-out game is not revealed");
        var thirdGroup = new NavigatorGroupIdentity("category:third", "Third");
        var occurrences = new[] { newGroup, thirdGroup };
        var revealState = new NavigatorGroupState();
        revealState.SetExpanded(2, newGroup, false);
        Check(revealState.FindRevealOccurrence(2, occurrences, group => group, oldGroup) == thirdGroup,
            "Prefer an already expanded category when the previous occurrence disappears");
        revealState.SetExpanded(2, thirdGroup, false);
        Check(revealState.FindRevealOccurrence(2, occurrences, group => group, oldGroup) == newGroup &&
            !revealState.IsExpanded(2, thirdGroup),
            "With collapsed destinations, pick the first projected occurrence and leave the other collapsed");
        revealState.SetExpanded(2, newGroup, true);
        Check(revealState.FindRevealOccurrence(2, occurrences, group => group, thirdGroup) == thirdGroup,
            "Keep the previous category occurrence when it still exists");
        Check(revealState.FindRevealOccurrence(4, new NavigatorGroupIdentity[0], group => group, oldGroup) == null,
            "No destination is chosen for a game missing from the filtered Navigator");
        var keyboardRows = new[] {
            new NavigatorProjectedRow { Id = first, GroupIdentity = oldGroup },
            new NavigatorProjectedRow { Id = second, GroupIdentity = thirdGroup },
            new NavigatorProjectedRow { Id = first, GroupIdentity = newGroup }
        };
        var keyboardState = new NavigatorGroupState();
        keyboardState.SetExpanded(2, thirdGroup, false);
        Func<NavigatorProjectedRow, NavigatorGroupIdentity> groupOf = row => row.GroupIdentity;
        Check(keyboardState.NextVisibleOccurrence(2, keyboardRows, groupOf, keyboardRows[0], null, true) == keyboardRows[2],
            "Down skips collapsed groups and reaches a distinct occurrence of the same game");
        Check(keyboardState.NextVisibleOccurrence(2, keyboardRows, groupOf, null, thirdGroup, false) == keyboardRows[0],
            "Up from a collapsed header finds the preceding visible occurrence");
        Check(keyboardState.NextVisibleOccurrence(2, keyboardRows, groupOf, null, null, true) == keyboardRows[0] &&
            keyboardState.NextVisibleOccurrence(2, keyboardRows, groupOf, null, null, false) == keyboardRows[2],
            "From neutral selection, Down starts at the first visible occurrence and Up at the last");
        Check(keyboardState.NextVisibleOccurrence(2, keyboardRows, groupOf, keyboardRows[2], null, true) == null,
            "Down at the last visible occurrence does not wrap");
        Check(NavigatorRefreshDecision.ClassifyRows(oldRows, visualRows) == NavigatorRowChange.Visual,
            "Indicator changes are visual across duplicate group rows");
        visualRows[0].Name = "Renamed";
        Check(NavigatorRefreshDecision.ClassifyRows(oldRows, visualRows) == NavigatorRowChange.Structural,
            "Name changes need rebuild");
        visualRows[0].Name = "Item"; visualRows[1].Group = "C";
        Check(NavigatorRefreshDecision.ClassifyRows(oldRows, visualRows) == NavigatorRowChange.Structural,
            "Group changes need rebuild");
        Check(NavigatorRefreshDecision.ClassifyRows(oldRows, visualRows.Take(1)) == NavigatorRowChange.Structural,
            "Group occurrence changes need rebuild");
        var activityBefore = new[] { new NavigatorProjectedRow { Id = first, Name = "Item", Group = "Last 7 Days", ActivityTicks = 10, GroupOrder = long.MaxValue } };
        var activityAfter = new[] { new NavigatorProjectedRow { Id = first, Name = "Item", Group = "Last 7 Days", ActivityTicks = 11, GroupOrder = long.MaxValue } };
        Check(NavigatorRefreshDecision.ClassifyRows(activityBefore, activityAfter) == NavigatorRowChange.Structural,
            "Updated activity within the same group rebuilds chronological order");
        var sortBefore = new[] { new NavigatorProjectedRow { Id = first, Name = "Item", Group = "A", SortValue = 10 } };
        var sortAfter = new[] { new NavigatorProjectedRow { Id = first, Name = "Item", Group = "A", SortValue = 11 } };
        Check(NavigatorRefreshDecision.ClassifyRows(sortBefore, sortAfter) == NavigatorRowChange.Structural,
            "Changed sort metadata rebuilds rows even when membership and title are unchanged");
        Check(NavigatorRefreshDecision.EffectiveGrouping(0, "CompletionStatus") == 4,
            "Default follows native completion grouping");
        Check(NavigatorRefreshDecision.EffectiveGrouping(0, "Series") == 5 &&
            NavigatorRefreshDecision.EffectiveGrouping(0, "Category") == 6 &&
            NavigatorRefreshDecision.EffectiveGrouping(0, "Platform") == 7,
            "Default follows supported native groups");
        Check(NavigatorRefreshDecision.EffectiveGrouping(2, "CompletionStatus") == 2,
            "Explicit Navigator grouping takes precedence");
        Check(NavigatorRefreshDecision.EffectiveGrouping(1, "Category") == 1 &&
            NavigatorRefreshDecision.EffectiveGrouping(0, "Category") == 6,
            "Custom rating categories follow native grouping only in default mode");
        Check(NavigatorRefreshDecision.EffectiveGrouping(4, "Category") == 8 &&
            NavigatorRefreshDecision.EffectiveGrouping(3, "Category") == 3,
            "Recent Activity mode is independent and old grouping indexes remain stable");
        Check(NavigatorRefreshDecision.EffectiveGrouping(4, "Category", 0) == 8 &&
            NavigatorRefreshDecision.EffectiveGrouping(4, "Category", 1) == 9 &&
            NavigatorRefreshDecision.EffectiveGrouping(2, "Category", 1) == 2,
            "Activity style changes only Recent Activity effective mode");
        Check(NavigatorRefreshDecision.EffectiveGrouping(0, "Name") == 0,
            "Unsupported native group remains flat");
        var groupState = new NavigatorGroupState();
        Check(groupState.IsExpanded(1, "Shared"), "New groups expand by default");
        groupState.SetExpanded(1, "Shared", false);
        Check(!groupState.IsExpanded(1, "Shared"), "Collapsed group survives view replacement");
        Check(groupState.IsExpanded(2, "Shared"), "Same group name in another mode is independent");
        groupState.SetExpanded(2, "Shared", true);
        Check(!groupState.IsExpanded(1, "Shared"), "Returning to prior mode restores its state");
        groupState.SetExpanded(1, "Offscreen", false);
        Check(!groupState.IsExpanded(1, "Offscreen"), "Offscreen group state does not need a WPF container");
        groupState.SetExpanded(1, "Shared", true);
        Check(groupState.IsExpanded(1, "Shared"), "Expanded group state survives view replacement");
        groupState.SetExpanded(8, "Last 7 Days", false);
        Check(!groupState.IsExpanded(8, "Last 7 Days") && groupState.IsExpanded(8, "Earlier This Month"),
            "Recent Activity preserves one collapsed group without closing others");
        groupState.SetExpanded(9, "Last 7 Days", true);
        Check(!groupState.IsExpanded(8, "Last 7 Days") && groupState.IsExpanded(9, "Last 7 Days"),
            "Hybrid and Detailed expansion states are independent");
        var messages = new List<string>();
        var disabled = new NavigatorDiagnostics(false, messages.Add);
        disabled.Record(baseline, false, false, false, false, false, 1, 0, 0);
        Check(messages.Count == 0, "Diagnostics default path emits nothing");
        var enabled = new NavigatorDiagnostics(true, messages.Add);
        enabled.Record(baseline, false, false, true, true, true, 4, 2, 1);
        Check(messages.Count == 2 && messages.Any(text => text.Contains("orderChanged=True") &&
            text.Contains("viewStateChanged=True") && text.Contains("projectionMs=")),
            "Opt-in diagnostics record reasons and rebuild timing");
        enabled.VisualUpdate(2);
        Check(messages.Any(text => text.Contains("visual-update occurrences=2")),
            "Opt-in diagnostics distinguish visual row updates from rebuilds");
        Check(messages.All(text => !text.Contains(first.ToString())),
            "Diagnostics never print preset identifiers");

        Console.WriteLine("PASS: " + checks + " Navigator refresh decision and diagnostic checks.");
    }

    static void OrganizationSelection(Guid first, Guid second)
    {
        var ungrouped = new NavigatorViewSnapshot { Grouping = "None", SortOrder = "Name", SortDirection = "Ascending" };
        var completion = new NavigatorViewSnapshot { Grouping = "CompletionStatus", SortOrder = "Name", SortDirection = "Ascending" };
        var series = new NavigatorViewSnapshot { Grouping = "Series", SortOrder = "Name", SortDirection = "Ascending" };
        var descending = new NavigatorViewSnapshot { Grouping = "None", SortOrder = "Name", SortDirection = "Descending" };
        var playtime = new NavigatorViewSnapshot { Grouping = "None", SortOrder = "Playtime", SortDirection = "Ascending" };
        var localOnly = new NavigatorViewSnapshot { Grouping = "None", SortOrder = "Name", SortDirection = "Ascending", NavigatorGrouping = 1 };
        var selection = new NavigatorOrganizationSelection();
        var empty = Array.Empty<Guid>();
        Func<Guid, bool> visible = id => id == first;

        selection.ObserveOrganization(ungrouped);
        Check(selection.ObserveSelection(completion, true, first, false), "Regrouping queues a cleared native selection");
        Check(selection.ObserveSelection(series, true, Guid.Empty, false), "Consecutive grouping changes keep the original ID");
        Check(selection.Take(true, empty, visible) == first, "Restore the same game if it remains in the filtered results");
        Check(selection.Take(true, empty, visible) == Guid.Empty, "Restoration is consumed once");

        foreach (var changed in new[] { descending, playtime }) {
            selection.ObserveOrganization(ungrouped);
            Check(selection.ObserveSelection(changed, true, first, false), "Native sorting or direction change can queue restoration");
            Check(selection.Take(true, empty, id => false) == Guid.Empty, "Never restore a filtered-out game");
        }

        selection.ObserveOrganization(ungrouped);
        selection.ObserveSelection(completion, true, first, false);
        selection.ObserveSelection(completion, true, Guid.Empty, true);
        selection.ObserveSelection(completion, true, second, false);
        Check(selection.Take(true, empty, visible) == Guid.Empty, "New selection followed by deliberate deselection invalidates the old game");

        selection.ObserveOrganization(ungrouped);
        Check(!selection.ObserveSelection(localOnly, true, first, false), "Independent Navigator grouping cannot restore native selection");
        selection.ObserveSelection(completion, true, first, false);
        Check(selection.Take(true, new[] { second }, visible) == Guid.Empty, "Never overwrite the live selection");
        selection.ObserveOrganization(ungrouped);
        selection.ObserveSelection(completion, true, first, false);
        selection.Cancel();
        Check(selection.Take(true, empty, visible) == Guid.Empty, "A newer input can cancel queued restoration");
        selection.ObserveOrganization(ungrouped);
        selection.ObserveSelection(completion, true, first, false);
        Check(selection.Take(false, empty, visible) == Guid.Empty, "View transitions stay with the Grid and Details restoration path");
    }
}
