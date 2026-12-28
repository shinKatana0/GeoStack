// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using GeoStack.Core;

namespace GeoStack.App;

public partial class CollectionFilterView : UserControl
{
    internal sealed class FacetChoice(string id, string label, Action<FacetChoice> changed) : Observable
    {
        public string Id => id;
        public string Label => label;
        private bool isChecked;
        public bool IsChecked
        {
            get => isChecked;
            set { if (isChecked == value) return; isChecked = value; Changed(); changed(this); }
        }
    }

    private sealed record PeriodChoice(string Title, CaptureDateFilter? Date)
    {
        public override string ToString() => Title;
    }
    private readonly HashSet<string> selectedPeople = new(StringComparer.Ordinal);
    private readonly HashSet<string> selectedEvents = new(StringComparer.Ordinal);
    private CollectionFilterIndex? index;
    private FacetChoice[] people = [], events = [];
    private bool updating;
    internal event Action? FilterChanged;
    internal event Action? CloseRequested;
    internal event Action? ClearRequested;
    internal IReadOnlySet<string> People => selectedPeople;
    internal IReadOnlySet<string> Events => selectedEvents;
    internal PeopleMatch Match => MatchMode.SelectedIndex == 1 ? PeopleMatch.All : PeopleMatch.Any;
    internal CaptureDateFilter Dates { get; private set; }
    internal int RestrictionCount => selectedPeople.Count + selectedEvents.Count + (Dates.IsActive ? 1 : 0);

    public CollectionFilterView()
    {
        InitializeComponent();
        MatchMode.SelectedIndex = 0;
        SetSection(PeopleTab);
    }

    internal void SetSnapshot(CollectionFilterIndex? snapshot)
    {
        index = snapshot;
        Reset();
        RebuildChoices();
        SetSection(PeopleTab);
    }

    internal void Reset()
    {
        updating = true;
        try
        {
            selectedPeople.Clear();
            selectedEvents.Clear();
            foreach (var choice in people.Concat(events)) choice.IsChecked = false;
            PeopleSearch.Clear();
            EventsSearch.Clear();
            MatchMode.SelectedIndex = 0;
            Dates = default;
            SyncDates();
        }
        finally { updating = false; }
        RefreshSelectors();
        RefreshLabels();
    }

    internal void Localize()
    {
        Heading.Text = Strings.Get("CollectionFilters");
        CloseButton.Content = Strings.Get("Close");
        ClearAllButton.Content = Strings.Get("CollectionClearAll");
        PeopleSearchLabel.Text = Strings.Get("CollectionPeopleSearch");
        EventsSearchLabel.Text = Strings.Get("CollectionEventsSearch");
        AnyMode.Content = Strings.Get("CollectionPeopleAny");
        AllMode.Content = Strings.Get("CollectionPeopleAll");
        ClearPeopleButton.Content = Strings.Get("CollectionClearPeople");
        ClearEventsButton.Content = Strings.Get("CollectionClearEvents");
        PeriodLabel.Text = Strings.Get("CollectionCapturePeriod");
        StartLabel.Text = Strings.Get("CollectionCaptureStart");
        EndLabel.Text = Strings.Get("CollectionCaptureEnd");
        DateFormat.Text = Strings.Get("CollectionCaptureFormat");
        ApplyDateButton.Content = Strings.Get("CollectionApplyDates");
        ClearDateButton.Content = Strings.Get("CollectionClearDates");
        foreach (var (control, label) in new (Control, TextBlock)[]
        {
            (PeopleSearch, PeopleSearchLabel), (EventsSearch, EventsSearchLabel), (PeriodPicker, PeriodLabel),
            (StartText, StartLabel), (EndText, EndLabel)
        }) AutomationProperties.SetName(control, label.Text);
        AutomationProperties.SetName(MatchMode, Strings.Get("CollectionPeopleMatch"));
        RebuildChoices();
    }

    private void RebuildChoices()
    {
        updating = true;
        try
        {
            people = MakeChoices(index?.People ?? [], selectedPeople);
            events = MakeChoices(index?.Events ?? [], selectedEvents);
            PeopleList.ItemsSource = people;
            EventsList.ItemsSource = events;
            var periods = new List<PeriodChoice> { new(Strings.Get("CollectionChoosePeriod"), null) };
            foreach (var year in (index?.Months ?? []).GroupBy(month => month.Year))
            {
                periods.Add(new(year.Key.ToString(CultureInfo.CurrentCulture), new(new(year.Key, 1, 1), new(year.Key, 12, 31))));
                foreach (var month in year)
                    periods.Add(new(month.ToString("Y", CultureInfo.CurrentCulture), new(month, new(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month)))));
            }
            PeriodPicker.ItemsSource = periods;
            SyncDates();
        }
        finally { updating = false; }
        RefreshSelectors();
        RefreshLabels();
    }

    private FacetChoice[] MakeChoices(IReadOnlyList<CollectionFacet> facets, HashSet<string> selected) => facets
        .OrderBy(facet => facet.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(facet => facet.Id, StringComparer.Ordinal)
        .GroupBy(facet => facet.Name, StringComparer.CurrentCultureIgnoreCase)
        .SelectMany(group => group.Select((facet, number) => MakeChoice(facet, group.Count() > 1 ? number + 1 : 0, selected)))
        .ToArray();

    private FacetChoice MakeChoice(CollectionFacet facet, int number, HashSet<string> selected)
    {
        var name = number == 0 ? facet.Name : $"{facet.Name} ({number})";
        var start = facet.Start?.ToString("d", CultureInfo.CurrentCulture);
        var end = facet.End?.ToString("d", CultureInfo.CurrentCulture);
        var dates = start == end || end == null ? start : start == null ? end : $"{start}–{end}";
        var label = dates == null ? $"{name} · {facet.Count:N0}" : $"{name} · {dates} · {facet.Count:N0}";
        return new FacetChoice(facet.Id, label, choice =>
        {
            if (updating) return;
            if (choice.IsChecked) selected.Add(choice.Id);
            else selected.Remove(choice.Id);
            NotifyChange();
        }) { IsChecked = selected.Contains(facet.Id) };
    }

    private void RefreshLabels()
    {
        static string Caption(string key, int count) => count == 0 ? Strings.Get(key) : $"{Strings.Get(key)} ({count})";
        PeopleTab.Content = Caption("CollectionPeople", People.Count);
        EventsTab.Content = Caption("CollectionEvents", Events.Count);
        DateTab.Content = Caption("CollectionDates", Dates.IsActive ? 1 : 0);
        ClearPeopleButton.IsEnabled = People.Count > 0;
        ClearEventsButton.IsEnabled = Events.Count > 0;
        MatchMode.IsEnabled = People.Count > 1;
        PeopleNotice.Text = people.Length == 0 ? Strings.Get("CollectionNoPeople") : Strings.Get("CollectionFacetCounts");
        EventsNotice.Text = events.Length == 0 ? Strings.Get("CollectionNoEvents") : Strings.Get("CollectionFacetCounts");
        PeopleSearchLabel.Visibility = PeopleSearch.Visibility = MatchMode.Visibility = PeopleList.Visibility = ClearPeopleButton.Visibility = people.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EventsSearchLabel.Visibility = EventsSearch.Visibility = EventsList.Visibility = ClearEventsButton.Visibility = events.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        UnknownDates.Content = string.Format(Strings.Get("CollectionUnknownDates"), index?.UnknownDates ?? 0);
    }

    private void RefreshSelectors()
    {
        if (PeopleList.ItemsSource != null) SetSearch(PeopleList, PeopleSearch.Text);
        if (EventsList.ItemsSource != null) SetSearch(EventsList, EventsSearch.Text);
    }

    private static void SetSearch(ListBox list, string text)
    {
        var query = text.Trim();
        CollectionViewSource.GetDefaultView(list.ItemsSource).Filter = item => item is FacetChoice choice &&
            (choice.IsChecked || query.Length == 0 || choice.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void NotifyChange()
    {
        RefreshLabels();
        FilterChanged?.Invoke();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e) { if (!updating) RefreshSelectors(); }
    private void MatchMode_Changed(object sender, SelectionChangedEventArgs e) { if (!updating && People.Count > 1) NotifyChange(); }
    private void Tab_Click(object sender, RoutedEventArgs e) => SetSection((Button)sender);

    private void SetSection(Button active)
    {
        foreach (var (button, pane) in new[] { (PeopleTab, PeoplePane), (EventsTab, EventsPane), (DateTab, DatePane) })
        {
            pane.Visibility = button == active ? Visibility.Visible : Visibility.Collapsed;
            button.FontWeight = button == active ? FontWeights.Bold : FontWeights.Normal;
            button.SetResourceReference(BorderBrushProperty, button == active ? "Accent" : "Line");
        }
    }

    private void ClearChoices(FacetChoice[] choices, HashSet<string> selected)
    {
        updating = true;
        try { selected.Clear(); foreach (var choice in choices) choice.IsChecked = false; }
        finally { updating = false; }
        RefreshSelectors();
        NotifyChange();
    }

    private void ClearPeople_Click(object sender, RoutedEventArgs e) => ClearChoices(people, selectedPeople);
    private void ClearEvents_Click(object sender, RoutedEventArgs e) => ClearChoices(events, selectedEvents);
    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();
    private void ClearAll_Click(object sender, RoutedEventArgs e) => ClearRequested?.Invoke();
    private void Panel_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; CloseRequested?.Invoke(); }
    }

    private void SyncDates()
    {
        StartText.Text = DateText(Dates.Start);
        EndText.Text = DateText(Dates.End);
        UnknownDates.IsChecked = Dates.UnknownOnly;
        StartText.IsEnabled = EndText.IsEnabled = !Dates.UnknownOnly;
        DateError.Text = "";
        PeriodPicker.SelectedIndex = 0;
    }

    private static string DateText(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private void UseDates(CaptureDateFilter date)
    {
        var changed = Dates != date;
        Dates = date;
        updating = true;
        try { SyncDates(); }
        finally { updating = false; }
        if (changed) NotifyChange();
        else RefreshLabels();
    }

    private void Period_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!updating && PeriodPicker.SelectedItem is PeriodChoice { Date: { } date }) UseDates(date);
    }

    private void ApplyDates()
    {
        if (UnknownDates.IsChecked == true) return;
        if (!TryDate(StartText.Text, out var start) || !TryDate(EndText.Text, out var end))
        {
            DateError.Text = Strings.Get("CollectionInvalidDate");
            return;
        }
        var date = new CaptureDateFilter(start, end);
        if (!date.IsValid) { DateError.Text = Strings.Get("CollectionInvalidInterval"); return; }
        UseDates(date);
    }

    private static bool TryDate(string text, out DateOnly? date)
    {
        date = null;
        text = text.Trim();
        if (text.Length == 0) return true;
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        date = parsed;
        return true;
    }

    private void ApplyDate_Click(object sender, RoutedEventArgs e) => ApplyDates();
    private void Date_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { ApplyDates(); e.Handled = true; } }
    private void ClearDate_Click(object sender, RoutedEventArgs e) => UseDates(default);
    private void UnknownDates_Click(object sender, RoutedEventArgs e) => UseDates(new(null, null, UnknownDates.IsChecked == true));
}
