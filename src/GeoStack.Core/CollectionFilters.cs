// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;

namespace GeoStack.Core;

public enum PeopleMatch { Any, All }

public readonly record struct CaptureDateFilter(DateOnly? Start, DateOnly? End, bool UnknownOnly = false)
{
    public bool IsActive => Start.HasValue || End.HasValue || UnknownOnly;
    public bool IsValid => (!Start.HasValue || !End.HasValue || Start <= End) && (!UnknownOnly || (!Start.HasValue && !End.HasValue));

    internal bool Matches(DateOnly? date) => UnknownOnly ? !date.HasValue
        : !IsActive || (date.HasValue && (!Start.HasValue || date >= Start) && (!End.HasValue || date <= End));
}

public sealed record CollectionFacet(string Id, string Name, int Count, DateOnly? Start = null, DateOnly? End = null);
public sealed record CollectionFilterResult(IReadOnlyList<MediaItem> Items, int Located);

/// <summary>A reusable view of the immutable, validated metadata in one imported snapshot.</summary>
public sealed class CollectionFilterIndex
{
    private sealed record Entry(MediaItem Item, string[] People, string[] Events, DateOnly? Date);
    private readonly Entry[] entries;
    public IReadOnlyList<CollectionFacet> People { get; }
    public IReadOnlyList<CollectionFacet> Events { get; }
    public IReadOnlyList<DateOnly> Months { get; }
    public int UnknownDates { get; }
    public string SnapshotId { get; }

    public CollectionFilterIndex(ExchangeCollection collection)
    {
        SnapshotId = collection.SnapshotId;
        var peopleCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var eventCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var months = new SortedSet<DateOnly>();
        entries = new Entry[collection.Items.Count];
        for (var i = 0; i < entries.Length; i++)
        {
            var media = collection.Items[i];
            using var metadata = JsonDocument.Parse(media.Imported!.MetadataJson);
            var people = ReadMembership(metadata.RootElement, "people", peopleCounts);
            var events = ReadMembership(metadata.RootElement, "events", eventCounts);
            var date = LocalDate(media.Captured);
            if (date is { } day) months.Add(new(day.Year, day.Month, 1));
            else UnknownDates++;
            entries[i] = new(media, people, events, date);
        }
        Months = months.Reverse().ToArray();
        using var entities = collection.EntitiesJson is { } json ? JsonDocument.Parse(json) : null;
        People = ReadFacets(entities, "people", "person_id", peopleCounts);
        Events = ReadFacets(entities, "events", "event_id", eventCounts);
    }

    public CollectionFilterResult Apply(IReadOnlySet<string> people, PeopleMatch peopleMatch,
        IReadOnlySet<string> events, CaptureDateFilter date, LibraryGpsFilter gps)
    {
        if (!date.IsValid) throw new ArgumentException("Invalid capture date interval", nameof(date));
        var items = new List<MediaItem>();
        var located = 0;
        foreach (var entry in entries)
        {
            var hasLocation = entry.Item.HasLocation;
            if (gps != LibraryGpsFilter.All && hasLocation != (gps == LibraryGpsFilter.WithGps)) continue;
            if (!date.Matches(entry.Date) || !Matches(entry.People, people, peopleMatch == PeopleMatch.All)
                || !Matches(entry.Events, events, false)) continue;
            items.Add(entry.Item);
            if (hasLocation) located++;
        }
        return new(items, located);
    }

    private static bool Matches(string[] membership, IReadOnlySet<string> selected, bool all)
    {
        if (selected.Count == 0) return true;
        if (all && membership.Length < selected.Count) return false;
        var matched = 0;
        foreach (var id in membership)
            if (selected.Contains(id) && (!all || ++matched == selected.Count)) return true;
        return false;
    }

    private static string[] ReadMembership(JsonElement record, string field, Dictionary<string, int> counts)
    {
        var ids = record.GetProperty(field).EnumerateArray().Select(value => value.GetString()!).ToArray();
        foreach (var id in ids) counts[id] = counts.GetValueOrDefault(id) + 1;
        return ids;
    }

    private static CollectionFacet[] ReadFacets(JsonDocument? entities, string field, string idField, Dictionary<string, int> counts)
    {
        if (entities == null) return [];
        var facets = new List<CollectionFacet>();
        foreach (var entity in entities.RootElement.GetProperty(field).EnumerateArray())
        {
            var name = entity.GetProperty("name").GetString();
            if (string.IsNullOrWhiteSpace(name)) continue;
            var id = entity.GetProperty(idField).GetString()!;
            facets.Add(new(id, name, counts.GetValueOrDefault(id), EventDate(entity, "started"), EventDate(entity, "ended")));
        }
        return facets.ToArray();
    }

    private static DateOnly? EventDate(JsonElement entity, string field) =>
        entity.TryGetProperty(field, out var value) ? LocalDate(value.GetProperty("value").GetString()) : null;

    private static DateOnly? LocalDate(string? capture) =>
        capture is { Length: >= 10 } && DateOnly.TryParseExact(capture.AsSpan(0, 10), "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
