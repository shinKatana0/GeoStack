// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GeoStack.Core;

namespace GeoStack.App;

public partial class MainWindow
{
    private async Task<bool> VerifyCollectionFilterStep(string? action, JsonElement step)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static string Value(JsonElement row, string name) => row.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
        static void Check(bool condition, string issue) { if (!condition) throw new IOException(issue); }
        switch (action)
        {
            case "filter-panel":
                if (!CollectionFilters.IsVisible) Click(CollectionFiltersButton);
                Click(Value(step,"Section") switch { "events"=>CollectionFilters.EventsTab,"dates"=>CollectionFilters.DateTab,_=>CollectionFilters.PeopleTab });
                Check(CollectionFilters.IsVisible && CollectionFilters.CloseButton.Focusable,"Filter panel failed to open");
                break;
            case "facet":
                var list=Value(step,"Kind")=="event"?CollectionFilters.EventsList:CollectionFilters.PeopleList;
                var choices=(CollectionFilterView.FacetChoice[])list.ItemsSource;
                var choice=choices.Single(option=>option.Id==Value(step,"Id"));
                choice.IsChecked=step.GetProperty("Enabled").GetBoolean();
                break;
            case "facet-search":
                var search=Value(step,"Kind")=="event"?CollectionFilters.EventsSearch:CollectionFilters.PeopleSearch;
                var results=Value(step,"Kind")=="event"?CollectionFilters.EventsList:CollectionFilters.PeopleList;
                search.Text=Value(step,"Query");
                Check(results.Items.Count==step.GetProperty("Count").GetInt32(),"Unexpected facet search results");
                search.Clear();
                break;
            case "people-mode":
                CollectionFilters.MatchMode.SelectedIndex=Value(step,"Mode")=="all"?1:0;
                break;
            case "dates":
                CollectionFilters.StartText.Text=Value(step,"Start");
                CollectionFilters.EndText.Text=Value(step,"End");
                Click(CollectionFilters.ApplyDateButton);
                if(Value(step,"Error") is { Length: > 0 } error)Check(CollectionFilters.DateError.Text==Strings.Get(error),"Invalid date feedback missing");
                break;
            case "date-period":
                CollectionFilters.PeriodPicker.SelectedItem=CollectionFilters.PeriodPicker.Items.Cast<object>().Single(option=>option.ToString()==Value(step,"Period"));
                break;
            case "unknown-dates":
                CollectionFilters.UnknownDates.IsChecked=true;
                CollectionFilters.UnknownDates.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                break;
            case "clear-dates": Click(CollectionFilters.ClearDateButton); break;
            case "clear-filters": Click(CollectionFilters.IsVisible?CollectionFilters.ClearAllButton:ClearCollectionFiltersButton); break;
            case "select-visible":
                SelectAllDisplayed();
                Check(selectedMedia.Ids.SetEquals(ViewModel.Selection.Select(item=>item.Id)),"Select All includes hidden items");
                break;
            case "selection-cleared":
                Check(selectedMedia.Ids.Count==0 && MediaGrid.SelectedItems.Count==0,"A filtered-out selection survived");
                break;
            case "hidden-navigation":
                var hidden=ViewModel.Items.Single(item=>item.Imported?.RecordId==Value(step,"RecordId"));
                var prior=ViewModel.Selection;
                await NavigateToMedia(hidden);
                Check(ReferenceEquals(prior,ViewModel.Selection),"Navigation exposed a filtered-out item");
                break;
            case "filter-offscreen":
                Atlas.SetComparisonCamera(51.5,0,12);
                await placesRefresh;
                UpdateIndicators();
                var offscreen=OutsideLocations.SelectMany(group=>group.Items).Select(item=>item.Id).ToHashSet(MediaItemIdComparer.Instance);
                Check(offscreen.Count>0 && offscreen.SetEquals(ViewModel.ScopeItems.Where(item=>item.HasLocation).Select(item=>item.Id)),"Offscreen items differ from the filtered GPS scope");
                Atlas.SetComparisonCamera(35.68,139.70,11);
                for(var attempt=0;attempt<100 && Atlas.VisibleMarkerBounds.Count==0;attempt++)await Task.Delay(16);
                Check(Atlas.VisibleMarkerBounds.Count>0,"The matching map stack was not rendered");
                break;
            case "preview-neighbor":
                var record=ViewModel.Selection.Single(item=>item.Imported?.RecordId==Value(step,"RecordId"));
                var visible=ViewModel.VisibleItems.Single(item=>item.Item.Id==record.Id);
                selectedMedia.Clear();selectedMedia.Set(record.Id,true);RestoreGridSelection();
                MediaGrid.SelectedItem=visible;
                Click(OpenPreviewButton);
                var window=importedPreviewWindow ?? throw new IOException("Imported preview missing");
                var panel=(DockPanel)window.Content;
                var buttons=panel.Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
                Check(!buttons[0].IsEnabled && buttons[1].IsEnabled,"Preview neighbor boundaries are incorrect");
                Click(buttons[1]);
                var label=panel.Children.OfType<TextBlock>().Single();
                var next=ViewModel.Selection.Single(item=>item.Imported?.RecordId==Value(step,"NextId"));
                var image=panel.Children.OfType<Image>().Single();
                for(var attempt=0;attempt<60 && image.Source==null;attempt++)await Task.Delay(50);
                Check(label.Text==next.Name && image.Source!=null && !buttons[1].IsEnabled,"Preview navigated outside the filtered selection");
                window.Close();
                break;
            case "filter-layout":
                Width=step.GetProperty("Width").GetInt32();Height=step.GetProperty("Height").GetInt32();
                ApplySettings(Value(step,"Language"),Value(step,"Theme"));UpdateLayout();
                Check((((SolidColorBrush)Application.Current.Resources["Background"]).Color.R<100)==(Value(step,"Theme")=="Dark"),"Wrong filter capture theme");
                var origin=CollectionFilters.TranslatePoint(new Point(),this);
                Check(CollectionFilters.ActualWidth>0 && CollectionFilters.ActualHeight>0 && origin.X>=0 && origin.Y>=0
                    && origin.X+CollectionFilters.ActualWidth<=ActualWidth && origin.Y+CollectionFilters.ActualHeight<=ActualHeight,
                    "Filter panel is clipped");
                break;
            case "filter-performance":
                await MeasureCollectionFilters();
                break;
            default: return false;
        }
        return true;
    }

    private async Task MeasureCollectionFilters()
    {
        if(ViewModel.Items.Count!=0)throw new IOException("Filter measurements require an empty synthetic profile");
        const string facets="""{"people":[{"person_id":"p1","name":"Maya"}],"events":[{"event_id":"e1","name":"Japan"}]}""";
        const string member="""{"people":["p1"],"events":["e1"]}""";
        const string other="""{"people":[],"events":[]}""";
        var rows=new List<object>();
        using var process=Process.GetCurrentProcess();
        foreach(var count in new[]{1000,10000,40000})
        {
            var collectionId=Guid.NewGuid().ToString();var snapshot=Guid.NewGuid().ToString();
            var collection=new ExchangeCollection(collectionId,snapshot,1,"Synthetic Japan", "", "{}", facets,
                Enumerable.Range(0,count).Select(i=>new MediaItem("",i%4==0?null:35.1+(i%80)*.01,i%4==0?null:136.2+(i%101)*.02,"Photo","2026-10-12")
                { Imported=new(collectionId,snapshot,$"r{i}",$"Synthetic media {i:D5}",null,null,null,i%5<2?member:other) }).ToArray());
            var projectionStart=Stopwatch.GetTimestamp();var index=new CollectionFilterIndex(collection);
            var projectionMs=Stopwatch.GetElapsedTime(projectionStart).TotalMilliseconds;
            ResetImportedNavigation();sidebarKey="AllMedia";Atlas.AllowImportedMarkerPreviews=false;
            ViewModel.ActivateSource(collection,index);CollectionFilters.SetSnapshot(index);
            Atlas.SetComparisonCamera(35.5,137,7);
            var person=((CollectionFilterView.FacetChoice[])CollectionFilters.PeopleList.ItemsSource).Single();
            person.IsChecked=true;person.IsChecked=false;
            await Dispatcher.InvokeAsync(UpdateLayout,DispatcherPriority.ApplicationIdle);
            var managedBefore=GC.GetTotalMemory(true);process.Refresh();var privateBefore=process.PrivateMemorySize64;
            long peak=privateBefore;
            var samples=new List<object>();
            for(var iteration=0;iteration<12;iteration++)
            {
                var render=Atlas.CompletedRenderSequence;
                var start=Stopwatch.GetTimestamp();
                person.IsChecked=!person.IsChecked;
                var publicationMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                await Dispatcher.InvokeAsync(UpdateLayout,DispatcherPriority.Render);
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                var visibleMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var expected=person.IsChecked?count*2/5:count;
                if(ViewModel.Selection.Count!=expected || Atlas.Items.Count!=expected)throw new IOException("Filter performance fixture membership mismatch");
                samples.Add(new{Matched=expected,MetadataMs=lastCollectionMetadataMilliseconds,PublicationMs=publicationMs,VisibleMs=visibleMs,
                    MapMs=Atlas.CompletedRenderSequence>render?(double?)Atlas.LastRenderMilliseconds:null});
                process.Refresh();peak=Math.Max(peak,process.PrivateMemorySize64);
            }
            var managedAfter=GC.GetTotalMemory(true);process.Refresh();
            rows.Add(new{Count=count,ProjectionMs=projectionMs,ManagedBefore=managedBefore,ManagedAfter=managedAfter,
                PrivateBefore=privateBefore,PrivateAfter=process.PrivateMemorySize64,PeakObservedPrivate=peak,Samples=samples});
        }
        File.WriteAllText(Path.Combine(App.DataDirectory,"collection-filter-performance.json"),JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
    }
}
