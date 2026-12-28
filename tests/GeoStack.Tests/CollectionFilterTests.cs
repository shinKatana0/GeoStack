// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using GeoStack.Core;
using Xunit;

namespace GeoStack.Tests;

public sealed class CollectionFilterTests
{
    private static readonly string Entities = """
        {"people":[{"person_id":"pA","name":"Alex"},{"person_id":"pa","name":"Alex"},{"person_id":"pB","name":"Morgan"}],
         "events":[{"event_id":"e1","name":"Trip","started":{"value":"2026-10-01T23:30:00"},"ended":{"value":"2026-10-02"}},
                   {"event_id":"e2","name":"Trip","started":{"value":"2025-12-31"},"ended":{"value":null}}]}
        """;

    private static MediaItem Item(string id, string? date, bool gps, string[]? people = null, string[]? events = null) =>
        new("", gps ? 35.0 : null, gps ? 139.0 : null, "Photo", date)
        {
            Imported = new("trip", "snapshot", id, id, null, null, null, JsonSerializer.Serialize(new
            {
                people = people ?? [], events = events ?? [], capture = new { value = date, utc_offset_minutes = (int?)null }
            }))
        };

    private static CollectionFilterIndex Fixture() => new(new("trip", "snapshot", 1, "Japan", "", "{}", Entities,
        [Item("both", "2026-10-01T23:59:59", true, ["pA", "pB", "pa"], ["e1", "e2"]),
         Item("one", "2026-10-31", false, ["pA"], ["e1"]),
         Item("duplicateName", "2025-12-31", true, ["pa"], ["e2"]),
         Item("eventOnly", "2026-01-01", false, events: ["e1"]),
         Item("unknown", null, false),
         Item("nextMonth", "2026-11-01", true, ["pB"], ["e2"])]));

    private static HashSet<string> Ids(params string[] values) => new(values, StringComparer.Ordinal);
    private static string[] Records(CollectionFilterResult result) => result.Items.Select(item => item.Imported!.RecordId).ToArray();

    [Fact]
    public void PeopleUseOrdinalIdentityAndAllPermitsAdditionalPeople()
    {
        var index = Fixture();
        Assert.Equal(2, index.People.Count(person => person.Name == "Alex"));
        Assert.Equal(["both", "one"], Records(index.Apply(Ids("pA"), PeopleMatch.Any, Ids(), default, LibraryGpsFilter.All)));
        Assert.Equal(["both", "duplicateName"], Records(index.Apply(Ids("pa"), PeopleMatch.Any, Ids(), default, LibraryGpsFilter.All)));
        Assert.Equal(["both", "one", "nextMonth"], Records(index.Apply(Ids("pA", "pB"), PeopleMatch.Any, Ids(), default, LibraryGpsFilter.All)));
        Assert.Equal(["both"], Records(index.Apply(Ids("pA", "pB"), PeopleMatch.All, Ids(), default, LibraryGpsFilter.All)));
        Assert.Contains("unknown", Records(index.Apply(Ids(), PeopleMatch.Any, Ids(), default, LibraryGpsFilter.All)));
    }

    [Fact]
    public void OverlappingEventsUseDistinctIdsAndAnOrUnion()
    {
        var index = Fixture();
        Assert.Equal(new DateOnly(2026, 10, 1), index.Events.Single(facet => facet.Id == "e1").Start);
        Assert.Equal(["both", "one", "eventOnly"], Records(index.Apply(Ids(), PeopleMatch.Any, Ids("e1"), default, LibraryGpsFilter.All)));
        Assert.Equal(["both", "duplicateName", "nextMonth"], Records(index.Apply(Ids(), PeopleMatch.Any, Ids("e2"), default, LibraryGpsFilter.All)));
        Assert.Equal(["both", "one", "duplicateName", "eventOnly", "nextMonth"], Records(index.Apply(Ids(), PeopleMatch.Any, Ids("e1", "e2"), default, LibraryGpsFilter.All)));
    }

    [Fact]
    public void CaptureDatesAreInclusiveLocalCalendarDaysWithExplicitUnknowns()
    {
        var index = Fixture();
        var first = new DateOnly(2026, 10, 1);
        CollectionFilterResult Filter(CaptureDateFilter date) => index.Apply(Ids(), PeopleMatch.Any, Ids(), date, LibraryGpsFilter.All);
        Assert.Equal(["both"], Records(Filter(new(first, first))));
        Assert.Equal(["both", "one"], Records(Filter(new(first, new(2026, 10, 31)))));
        Assert.Equal(["both", "one", "eventOnly", "nextMonth"], Records(Filter(new(new(2026, 1, 1), new(2026, 12, 31)))));
        Assert.Equal(["duplicateName"], Records(Filter(new(null, new(2025, 12, 31)))));
        Assert.Equal(["unknown"], Records(Filter(new(null, null, true))));
        Assert.Equal(1, index.UnknownDates);
        Assert.Throws<ArgumentException>(() => Filter(new(first.AddDays(1), first)));
    }

    [Fact]
    public void AllCategoriesIntersectAndCanBeClearedSeparately()
    {
        var index = Fixture();
        var october = new CaptureDateFilter(new(2026, 10, 1), new(2026, 10, 31));
        var people = Ids("pA"); var events = Ids("e1");
        Assert.Equal(["both"], Records(index.Apply(people, PeopleMatch.Any, events, october, LibraryGpsFilter.WithGps)));
        var unlocated = index.Apply(people, PeopleMatch.Any, events, october, LibraryGpsFilter.WithoutGps);
        Assert.Equal(["one"], Records(unlocated)); Assert.Equal(0, unlocated.Located);
        Assert.Empty(index.Apply(Ids("pB"), PeopleMatch.Any, events, october, LibraryGpsFilter.WithoutGps).Items);
        Assert.Equal(["both", "one"], Records(index.Apply(people, PeopleMatch.Any, events, october, LibraryGpsFilter.All)));
        Assert.Equal(6, index.Apply(Ids(), PeopleMatch.Any, Ids(), default, LibraryGpsFilter.All).Items.Count);
    }
}
