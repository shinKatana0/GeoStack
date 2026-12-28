// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Windows;
using GeoStack.Core;

namespace GeoStack.App;

public partial class MainWindow
{
    private Window? importedPreviewWindow;
    private double lastCollectionMetadataMilliseconds;

    private LibraryGpsFilter SidebarGpsFilter => sidebarKey switch
    {
        "WithGps" => LibraryGpsFilter.WithGps,
        "NoGps" => LibraryGpsFilter.WithoutGps,
        _ => LibraryGpsFilter.All
    };

    private int ActiveCollectionRestrictionCount => CollectionFilters.RestrictionCount + (SidebarGpsFilter == LibraryGpsFilter.All ? 0 : 1);

    private void InitializeCollectionFiltering()
    {
        CollectionFilters.FilterChanged += async () => await ApplyCollectionViewAsync();
        CollectionFilters.CloseRequested += HideCollectionFilters;
        CollectionFilters.ClearRequested += async () => await ClearCollectionFiltersAsync();
    }

    private void RefreshCollectionFilterActions()
    {
        var active = ViewModel.IsImportedSource;
        CollectionFilterActions.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        CollectionFiltersButton.IsEnabled = CollectionFilters.IsEnabled = ViewModel.CanChangeSource;
        ClearCollectionFiltersButton.IsEnabled = ViewModel.CanChangeSource;
        var count = ActiveCollectionRestrictionCount;
        var caption = Strings.Get("CollectionFilters");
        CollectionFiltersButton.Content = count == 0 ? caption : $"{caption} ({count})";
        ClearCollectionFiltersButton.Content = Strings.Get("CollectionClearAll");
        ClearCollectionFiltersButton.Visibility = count == 0 ? Visibility.Collapsed : Visibility.Visible;
        CollectionFilters.ClearAllButton.IsEnabled = count > 0;
        var hint = !active || count == 0 ? null : ViewModel.ScopeItems.Count == 0 ? "CollectionNoMatches"
            : ViewModel.ImportedLocated == 0 ? "CollectionNoMatchMarkers" : null;
        CollectionFilterHint.Text = hint == null ? "" : Strings.Get(hint);
        CollectionFilterHint.Visibility = hint == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ToggleCollectionFilters_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsImportedSource || !ViewModel.CanChangeSource) return;
        if (CollectionFilters.IsVisible) HideCollectionFilters();
        else { CollectionFilters.Visibility = Visibility.Visible; CollectionFilters.CloseButton.Focus(); }
    }

    private void HideCollectionFilters()
    {
        if (!CollectionFilters.IsVisible) return;
        CollectionFilters.Visibility = Visibility.Collapsed;
        CollectionFiltersButton.Focus();
    }

    private void ResetImportedNavigation()
    {
        selectedMedia.Clear();
        sidebarHistory.Clear();
        sidebarPlace = null;
        ++previewVersion;
        PreviewImage.Source = null;
        PreviewName.Text = PreviewDetails.Text = "";
        PreviewMessage.Text = Strings.Get("SelectMedia");
        importedPreviewWindow?.Close();
        Atlas.ClearMediaNavigation();
        BackLocationButton.Visibility = Visibility.Collapsed;
    }

    private async Task ApplyCollectionViewAsync()
    {
        if (!ViewModel.IsImportedSource || !ViewModel.CanChangeSource) return;
        ResetImportedNavigation();
        Atlas.AllowImportedMarkerPreviews = false;
        RefreshActiveScope(filtersChanged: true);
        RefreshCollectionFilterActions();
        await ShowSelection(ViewModel.ScopeItems, ImportedScopeTitle(), null, loadThumbnails: false);
    }

    private string ImportedScopeTitle() => SidebarGpsFilter == LibraryGpsFilter.All
        ? ViewModel.ActiveCollectionTitle ?? Strings.Get("AllMedia") : Strings.Get(sidebarKey);

    private void EvaluateCollectionScope(LibraryGpsFilter gps)
    {
        var started = Stopwatch.GetTimestamp();
        ViewModel.ApplyCollectionFilters(CollectionFilters.People, CollectionFilters.Match, CollectionFilters.Events, CollectionFilters.Dates, gps);
        lastCollectionMetadataMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private async void ClearCollectionFilters_Click(object sender, RoutedEventArgs e) => await ClearCollectionFiltersAsync();

    private async Task ClearCollectionFiltersAsync()
    {
        if (!ViewModel.IsImportedSource || !ViewModel.CanChangeSource) return;
        CollectionFilters.Reset();
        sidebarKey = "AllMedia";
        await ApplyCollectionViewAsync();
    }
}
