using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using HeliumNavigator;

class NavigatorProjectionTests
{
    static int checks;
    static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    static void Main()
    {
        var alpha = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var beta = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var gamma = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var iconCalls = 0;
        var games = new[] {
            new NavigatorSource { Id = beta, Name = "Item Z", SortingName = "Zeta", Icon = "icon-a", IsInstalled = true, Favorite = true, Groups = new[]{"Series B","Series B","Series A"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = alpha, Name = "Café", SortingName = "Alpha", Groups = new[]{"Series A"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = gamma, Name = null, SortingName = null, Icon = " ", Groups = new string[0].Select(name => new NavigatorGroupIdentity("name:" + name, name)) }
        };
        var plain = NavigatorProjection.Build(games, 0, icon => { iconCalls++; return "full/" + icon; });
        Check(plain.Select(row => row.Id).SequenceEqual(new[]{beta,alpha,gamma}), "Preserve native ungrouped order");
        var reverse = NavigatorProjection.Build(games.Reverse(), 0, icon => icon);
        Check(reverse.Select(row => row.Id).SequenceEqual(new[]{gamma,alpha,beta}),
            "Native direction and changed sequence pass through without alphabetical sorting");
        var tied = NavigatorProjection.Build(new[] {
            new NavigatorSource { Id = beta, Name = "Second", SortingName = "Same" },
            new NavigatorSource { Id = alpha, Name = "First", SortingName = "Same" }
        }, 0, icon => icon);
        Check(tied.Select(row => row.Id).SequenceEqual(new[]{beta,alpha}),
            "Native tie order is preserved");
        Check(plain.All(row => row.Group == ""), "Ungrouped rows have no group");
        Check(plain[0].IsInstalled && plain[0].Favorite && !plain[1].IsInstalled && !plain[1].Favorite,
            "Installation and favorite state project without changing order");
        Check(plain[2].Name == "Untitled" && plain[2].Key == "", "Null title keeps prior display and search behavior");
        Check(plain[0].IconPath == "full/icon-a" && iconCalls == 1, "Resolve nonblank icon once per game");
        Check(NavigatorProjection.Matches(plain[1].Key, NavigatorProjection.SearchKey("cafe")), "Accent-insensitive search");
        Check(NavigatorProjection.Matches(plain[1].Key, NavigatorProjection.SearchKey("")), "Empty search matches all rows");
        Check(!NavigatorProjection.Matches(plain[0].Key, NavigatorProjection.SearchKey("cafe")), "Search excludes unrelated rows");
        var grouped = NavigatorProjection.Build(games, 1, icon => { iconCalls++; return "full/" + icon; });
        Check(grouped.Count == 4, "Multi-group rows plus fallback group");
        Check(grouped.Select(row => row.Group).SequenceEqual(new[]{"Series A","Series A","Series B","None"}), "Unassigned group follows assigned groups");
        Check(grouped.Select(row => row.Id).SequenceEqual(new[]{beta,alpha,beta,gamma}), "Preserve native order within independent groups");
        var groupedReverse = NavigatorProjection.Build(games.Reverse(), 1, icon => icon);
        Check(groupedReverse.Select(row => row.Id).SequenceEqual(new[]{alpha,beta,beta,gamma}),
            "Independent group headings stay sorted while members follow native order");
        Check(grouped.Count(row => row.Id == beta) == 2 && iconCalls == 2, "Duplicate memberships removed; icon resolved once per game");
        var ratingCategories = NavigatorProjection.Build(new[] {
            new NavigatorSource { Id = alpha, Name = "Unrated item", Groups = new[] { "☆" }.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = beta, Name = "Rated item", Groups = new[] { "★★★★★" }.Select(name => new NavigatorGroupIdentity("name:" + name, name)) }
        }, 6, icon => icon);
        Check(ratingCategories.Select(row => row.Group).OrderBy(value => value).SequenceEqual(new[] { "☆", "★★★★★" }.OrderBy(value => value)),
            "Native Category grouping preserves custom star categories including unrated");
        Check(NavigatorProjection.DistinctGameCount(grouped.Select(row => row.Id)) == 3, "Displayed count deduplicates games");
        Check(NavigatorProjection.Build(null, 0, icon => icon).Count == 0, "Missing collection projects to empty list");
        var now = new DateTime(2026, 3, 20, 12, 0, 0);
        var recent = new[] {
            new NavigatorSource { Id = Guid.NewGuid(), Name = "older recent", LastActivity = now.AddDays(-2) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "newer recent", LastActivity = now.AddHours(-1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "seven-day boundary", LastActivity = now.AddDays(-7) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "earlier month", LastActivity = now.AddDays(-8) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "older February", LastActivity = new DateTime(2026, 2, 1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "newer February", LastActivity = new DateTime(2026, 2, 28) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "January", LastActivity = new DateTime(2026, 1, 31) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "missing" },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "future", LastActivity = now.AddMinutes(1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "invalid", LastActivity = DateTime.MinValue }
        };
        var activity = NavigatorProjection.Build(recent, 8, icon => icon, now);
        Check(activity.Count == recent.Length, "Each game has exactly one activity occurrence");
        Check(activity.Take(3).All(row => row.Group == "Last 7 Days") &&
            activity.Take(3).Select(row => row.Name).SequenceEqual(new[] { "newer recent", "older recent", "seven-day boundary" }),
            "Rolling window is inclusive and newest first");
        Check(activity[3].Group == "Earlier This Month", "Earlier current-month activity follows seven-day group");
        Check(activity[4].Name == "newer February" && activity[5].Name == "older February" &&
            activity[4].Group == activity[5].Group && activity[6].Name == "January",
            "Previous months are newest first, with newest games first inside each month");
        Check(activity.Skip(7).All(row => row.Group == "No Recorded Activity"),
            "Missing, future and invalid timestamps have no recorded activity");
        var crossingMonth = NavigatorProjection.Build(new[] {
            new NavigatorSource { Id = alpha, Name = "previous month", LastActivity = new DateTime(2026, 2, 28) }
        }, 8, icon => icon, new DateTime(2026, 3, 2));
        Check(crossingMonth.Single().Group == "Last 7 Days", "Rolling window takes precedence over month boundary");
        var crossingYear = NavigatorProjection.Build(new[] {
            new NavigatorSource { Id = alpha, Name = "previous year", LastActivity = new DateTime(2025, 12, 31) }
        }, 8, icon => icon, new DateTime(2026, 1, 3));
        Check(crossingYear.Single().Group == "Last 7 Days", "Rolling window crosses year boundary");
        Check(NavigatorProjection.Build(recent.Take(2), 8, icon => icon, now).Count == 2 &&
            NavigatorProjection.Matches(activity[0].Key, NavigatorProjection.SearchKey("newer")),
            "Activity projection retains native filter subset and local search keys");
        var autumn = new DateTime(2026, 10, 20, 12, 0, 0);
        var archive = new[] {
            new NavigatorSource { Id = Guid.NewGuid(), Name = "year 2024", LastActivity = new DateTime(2024, 11, 1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "older 2025", LastActivity = new DateTime(2025, 1, 10) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "September", LastActivity = new DateTime(2026, 9, 30) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "newer 2025", LastActivity = new DateTime(2025, 12, 31) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "August", LastActivity = new DateTime(2026, 8, 3) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "this month", LastActivity = new DateTime(2026, 10, 1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "this week", LastActivity = autumn.AddDays(-1) },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "no activity" }
        };
        var hybrid = NavigatorProjection.Build(archive, 8, icon => icon, autumn);
        Check(hybrid.Select(row => row.Group).SequenceEqual(new[] {
            "Last 7 Days", "Earlier This Month", "September 2026",
            "August 2026", "2025", "2025", "2024", "No Recorded Activity"
        }), "Hybrid groups current-year months and previous years chronologically");
        Check(hybrid[4].Name == "newer 2025" && hybrid[5].Name == "older 2025",
            "Hybrid orders games newest first within an annual group");
        var detailed = NavigatorProjection.Build(archive, 9, icon => icon, autumn);
        Check(detailed.Count == archive.Length && detailed[4].Group != detailed[5].Group &&
            detailed[4].Name == "newer 2025" && detailed[5].Name == "older 2025" &&
            detailed[6].Group == "November 2024",
            "Detailed retains individual month-year groups and prior ordering");
        var previousCulture = Thread.CurrentThread.CurrentCulture;
        try {
            foreach (var culture in new[] { "pt-BR", "en-US" }) {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                var localizedHybrid = NavigatorProjection.Build(archive, 8, icon => icon, autumn);
                var localizedDetailed = NavigatorProjection.Build(archive, 9, icon => icon, autumn);
                Check(localizedHybrid.Select(row => row.Group).SequenceEqual(new[] {
                    "Last 7 Days", "Earlier This Month", "September 2026", "August 2026",
                    "2025", "2025", "2024", "No Recorded Activity"
                }), "Hybrid English labels under " + culture);
                Check(localizedDetailed.Select(row => row.Group).SequenceEqual(new[] {
                    "Last 7 Days", "Earlier This Month", "September 2026", "August 2026",
                    "December 2025", "January 2025", "November 2024", "No Recorded Activity"
                }), "Detailed English labels across years under " + culture);
                Check(localizedHybrid.Select(row => row.Id).SequenceEqual(hybrid.Select(row => row.Id)) &&
                    localizedDetailed.Select(row => row.Id).SequenceEqual(detailed.Select(row => row.Id)),
                    "Culture does not change chronological order under " + culture);
            }
        } finally { Thread.CurrentThread.CurrentCulture = previousCulture; }
        Check(hybrid.Select(row => row.Id).SequenceEqual(detailed.Select(row => row.Id)),
            "Style switch changes headings without changing chronological game order");
        var delta = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var sortingClock = new DateTime(2026, 10, 20, 12, 0, 0);
        var sortable = new[] {
            new NavigatorSource { Id = alpha, Name = "Beta", LastActivity = sortingClock.AddDays(-3),
                Playtime = 0, ReleaseDate = new DateTime(2021, 1, 1), Groups = new[]{"Second"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = beta, Name = "Alpha", LastActivity = sortingClock.AddDays(-1),
                Playtime = 50, ReleaseDate = new DateTime(2020, 5, 1), Groups = new[]{"First","Second"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = gamma, Name = "Gamma", Playtime = 50,
                Groups = new[]{"First"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) },
            new NavigatorSource { Id = delta, Name = null, LastActivity = DateTime.MinValue,
                Playtime = 70, ReleaseDate = DateTime.MinValue, Groups = new[]{"First"}.Select(name => new NavigatorGroupIdentity("name:" + name, name)) }
        };
        Guid[] Sorted(NavigatorSortMode mode, bool descending = false) =>
            NavigatorProjection.Build(sortable, 0, icon => icon, sortingClock, mode, descending)
                .Select(row => row.Id).ToArray();
        Check(Sorted(NavigatorSortMode.FollowingPlaynite, true).SequenceEqual(new[]{alpha,beta,gamma,delta}),
            "Following Playnite preserves incoming native order without double reversing");
        Check(Sorted(NavigatorSortMode.Name).SequenceEqual(new[]{beta,alpha,gamma,delta}) &&
            Sorted(NavigatorSortMode.Name, true).SequenceEqual(new[]{gamma,alpha,beta,delta}),
            "Name ascending and descending keep missing title last");
        var titleFixture = new[] {
            new NavigatorSource { Id = alpha, Name = "The Lantern", SortingName = "Lantern" },
            new NavigatorSource { Id = beta, Name = "A Voyage", SortingName = "" },
            new NavigatorSource { Id = gamma, Name = "An Orchard", SortingName = "  " },
            new NavigatorSource { Id = delta, Name = "Chronicles: Dawn", SortingName = "Chronicles 02" },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "Chronicles: Midnight", SortingName = "Chronicles 01" },
            new NavigatorSource { Id = Guid.NewGuid(), Name = "The Lantern", SortingName = "Lantern" },
            new NavigatorSource { Id = Guid.NewGuid(), Name = null, SortingName = " " }
        };
        var duplicates = new[] { titleFixture[0].Id, titleFixture[5].Id }.OrderBy(id => id).ToArray();
        var nameAsc = NavigatorProjection.Build(titleFixture.Reverse(), 0, icon => icon, sortingClock, NavigatorSortMode.Name);
        var nameDesc = NavigatorProjection.Build(titleFixture, 0, icon => icon, sortingClock, NavigatorSortMode.Name, true);
        Check(nameAsc.Select(row => row.Name).SequenceEqual(new[] {
            "A Voyage", "An Orchard", "Chronicles: Midnight", "Chronicles: Dawn", "The Lantern", "The Lantern", "Untitled"
        }), "Name uses stored sort keys, with unmodified displayed title and no manual article stripping");
        Check(nameDesc.Select(row => row.Name).SequenceEqual(new[] {
            "The Lantern", "The Lantern", "Chronicles: Dawn", "Chronicles: Midnight", "An Orchard", "A Voyage", "Untitled"
        }), "Descending reverses the primary key and keeps missing keys last");
        Check(nameAsc.Skip(4).Take(2).Select(row => row.Id).SequenceEqual(duplicates) &&
            nameDesc.Take(2).Select(row => row.Id).SequenceEqual(duplicates),
            "Duplicate titles and sort keys tie by stable ID in either direction");
        Check(NavigatorProjection.Build(titleFixture, 0, icon => icon, sortingClock, NavigatorSortMode.FollowingPlaynite, true)
            .Select(row => row.Id).SequenceEqual(titleFixture.Select(game => game.Id)), "Native sequence ignores Navigator sort keys");
        Check(Sorted(NavigatorSortMode.LastPlayed).SequenceEqual(new[]{alpha,beta,gamma,delta}) &&
            Sorted(NavigatorSortMode.LastPlayed, true).SequenceEqual(new[]{beta,alpha,gamma,delta}),
            "Last Played dates sort both directions and missing activity stays last");
        Check(Sorted(NavigatorSortMode.Playtime).SequenceEqual(new[]{alpha,beta,gamma,delta}) &&
            Sorted(NavigatorSortMode.Playtime, true).SequenceEqual(new[]{delta,beta,gamma,alpha}),
            "Zero playtime is a valid value and equal values tie by name");
        Check(Sorted(NavigatorSortMode.ReleaseDate).SequenceEqual(new[]{beta,alpha,gamma,delta}) &&
            Sorted(NavigatorSortMode.ReleaseDate, true).SequenceEqual(new[]{alpha,beta,gamma,delta}),
            "Release Date orders both directions with missing dates last");
        var groupedSort = NavigatorProjection.Build(sortable, 1, icon => icon, sortingClock,
            NavigatorSortMode.Playtime, true);
        Check(groupedSort.Select(row => row.Group).SequenceEqual(new[]{"First","First","First","Second","Second"}) &&
            groupedSort.Take(3).Select(row => row.Id).SequenceEqual(new[]{delta,beta,gamma}) &&
            groupedSort.Skip(3).Select(row => row.Id).SequenceEqual(new[]{beta,alpha}),
            "Independent groups retain structure while each group follows selected sort");
        Check(groupedSort.Count(row => row.Id == beta) == 2,
            "A selected game retains its identity across multiple sorted group occurrences");
        var filteredSort = NavigatorProjection.Build(sortable.Where(game => game.Id != beta), 0,
            icon => icon, sortingClock, NavigatorSortMode.Playtime, true);
        Check(filteredSort.All(row => row.Id != beta) && filteredSort.Count == 3,
            "Sorting a filtered source never reintroduces excluded games");
        var tie = NavigatorProjection.Build(new[] {
            new NavigatorSource { Id = beta, Name = "Same", Playtime = 9 },
            new NavigatorSource { Id = alpha, Name = "Same", Playtime = 9 }
        }, 0, icon => icon, sortingClock, NavigatorSortMode.Playtime, true);
        Check(tie.Select(row => row.Id).SequenceEqual(new[]{alpha,beta}),
            "Equal values and equal names break ties by stable identity");
        Check(NavigatorSortPolicy.ValidMode(-1) == NavigatorSortMode.FollowingPlaynite &&
            NavigatorSortPolicy.ValidMode(99) == NavigatorSortMode.FollowingPlaynite,
            "Unknown saved sort modes migrate to native ordering");
        foreach (var grouping in new[] { 8, 9 }) {
            var inherited = NavigatorProjection.Build(sortable, grouping, icon => icon, sortingClock);
            var ascending = NavigatorProjection.Build(sortable, grouping, icon => icon, sortingClock, NavigatorSortMode.Playtime);
            var descending = NavigatorProjection.Build(sortable, grouping, icon => icon, sortingClock, NavigatorSortMode.Playtime, true);
            Check(inherited.Take(2).Select(row => row.Id).SequenceEqual(new[] { beta, alpha }),
                "Recent Activity defaults to newest first within each group");
            Check(ascending.Take(2).Select(row => row.Id).SequenceEqual(new[] { alpha, beta }) &&
                descending.Take(2).Select(row => row.Id).SequenceEqual(new[] { beta, alpha }),
                "Recent Activity applies independent direction within each group");
            Check(ascending.Select(row => row.GroupIdentity).SequenceEqual(inherited.Select(row => row.GroupIdentity)) &&
                descending.Select(row => row.GroupIdentity).SequenceEqual(inherited.Select(row => row.GroupIdentity)),
                "Changing direction preserves chronological group identities, counts, and missing-last placement");
        }
        PerformanceCampaign();
        Console.WriteLine("PASS: " + checks + " NavigatorProjection checks.");
    }

    static void PerformanceCampaign()
    {
        var clock = new DateTime(2026, 10, 20, 12, 0, 0);
        foreach (var size in new[] { 100, 1000, 5000 }) {
            var games = Enumerable.Range(1, size).Select(i => new NavigatorSource {
                Id = new Guid(i, 0, 0, new byte[8]), Name = "Synthetic " + i,
                SortingName = "Sort " + (size - i), Groups = new[] { "A", "B", "C" }.Select(name => new NavigatorGroupIdentity("name:" + name, name))
            }).ToArray();
            NavigatorProjection.Build(games, 1, x => x, clock, NavigatorSortMode.Name);
            var times = new double[9]; var allocations = new long[9];
            for (int run = 0; run < times.Length; run++) {
                long start = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var rows = NavigatorProjection.Build(games, 1, x => x, clock, NavigatorSortMode.Name, run % 2 != 0);
                watch.Stop();
                allocations[run] = GC.GetAllocatedBytesForCurrentThread() - start;
                times[run] = watch.Elapsed.TotalMilliseconds;
                Check(rows.Count == size * 3 && NavigatorProjection.DistinctGameCount(rows.Select(row => row.Id)) == size,
                    "Repeated reorganization retains synthetic membership");
            }
            Array.Sort(times); Array.Sort(allocations);
            Console.WriteLine("PERF synthetic n=" + size + " runs=9 medianMs=" + times[4].ToString("F2", CultureInfo.InvariantCulture) +
                " p95Ms=" + times[8].ToString("F2", CultureInfo.InvariantCulture) + " medianBytes=" + allocations[4] +
                " p95Bytes=" + allocations[8] + " WPF_NOT_MEASURED");
        }
    }
}
