// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeoStack.Core;

namespace GeoStack.App;

public partial class MainWindow
{
    private readonly TaskCompletionSource libraryInitialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private OffscreenIndex? places;
    private readonly DispatcherTimer edgeTimer = new() { Interval=TimeSpan.FromMilliseconds(160) };
    private IReadOnlyList<OffscreenGroup> outside=[];
    private readonly LocationHistory<(MediaItem[] Items,string Title,string? Selected,MediaCluster? Place,string Key)> sidebarHistory=new();
    private int placesVersion;
    private CancellationTokenSource? placesCancellation;
    internal IReadOnlyList<OffscreenGroup> OutsideLocations => outside;
    private void InitializeBrowsing()
    {
        edgeTimer.Tick += (_,_) => { edgeTimer.Stop(); UpdateIndicators(); };
        Atlas.SizeChanged += (_,_) => LibraryBadge.MaxWidth=Math.Max(120,Atlas.ActualWidth-110);
        Atlas.ViewportChanged += () => { RefreshZoomActions();edgeTimer.Stop();edgeTimer.Start(); };
        Atlas.NavigationStarting += () => sidebarHistory.Push((ViewModel.Selection.ToArray(),ViewModel.SidebarTitle,Atlas.SelectedMediaId,sidebarPlace,sidebarKey));
        Closed += (_,_) => {edgeTimer.Stop();placesCancellation?.Cancel();};
        PreviewKeyDown += (_,e) => { if(e.Key==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt) { BackLocation_Click(this,new());e.Handled=true; } };
    }
    private async Task RebuildPlaces()
    {
        placesCancellation?.Cancel();var cancellation=new CancellationTokenSource();placesCancellation=cancellation;
        var version=++placesVersion; var media=ActiveMapItems();
        try {
            await Task.Delay(250,cancellation.Token);
            var built=await Task.Run(()=>{using var batch=media.Any(m=>m.HasLocation)?App.LocationResolver.BeginBatch():null;return new OffscreenIndex(media,(lat,lon)=>App.LocationResolver.Resolve(lat,lon),cancellation.Token);});
            if(version!=placesVersion)return;places=built;UpdateIndicators();
        } catch(OperationCanceledException) { }
        finally {if(placesCancellation==cancellation)placesCancellation=null;cancellation.Dispose();}
    }
    private void LocalizeBrowsing()
    {
        OpenPreviewButton.Content=Strings.Get("OpenPreview"); SortButton.Content=Strings.Get(ViewModel.SortNewest?"SortDate":"SortName");
        MapTooltips.Set(BackLocationButton,"BackLocation"); AutomationProperties.SetName(BackLocationButton,Strings.Get("BackLocation"));
        OpenPreviewButton.ToolTip=Strings.Get("PreviewShortcut"); UpdateIndicators();
    }
    private void UpdateIndicators()
    {
        if(places==null)return;
        MapContextLabel.Text=Strings.Get("ContextCoverage");
        var map=Atlas.Tiles.Catalog.Packages.FirstOrDefault(m=>m.Id==Atlas.Tiles.Catalog.Preferred);
        var camera=Atlas.Camera;var corners=new[]{Geo.Unproject(camera.X-camera.Width/camera.World/2,camera.Y-camera.Height/camera.World/2),Geo.Unproject(camera.X+camera.Width/camera.World/2,camera.Y+camera.Height/camera.World/2)};
        var fallback=Atlas.TileZoom>=10 && (map==null || corners.Any(p=>!map.CoversBounds(Math.Min(Atlas.TileZoom,map.MaxZoom),p.Latitude,Geo.WrapLongitude(p.Longitude))));
        MapContextNotice.Visibility=fallback && !ViewModel.IsEmpty && Atlas.ActualHeight>400?Visibility.Visible:Visibility.Collapsed;
        outside=places.Outside(Atlas.Camera); var positions=OffscreenIndex.Place(outside,Atlas.Camera,reserved:Atlas.VisibleMarkerBounds.Select(r=>(r.X,r.Y,r.Width,r.Height)).ToArray());
        EdgeIndicators.Children.Clear();
        foreach(var position in positions)
        {
            var group=position.Group;var label=group.Name?.Display(App.Settings.Language) ?? Strings.Get("OtherLocations");
            var button=new Button { Content=new TextBlock { Text=position.Arrow+" "+label+" · "+group.Items.Count,TextTrimming=TextTrimming.CharacterEllipsis },Width=148,Height=32,Padding=new(8,3,8,3),Margin=new(0),ToolTip=Strings.Get("GoToLocation")+": "+label+" · "+group.Items.Count+" "+Strings.Get("Count") };
            AutomationProperties.SetName(button,(string)button.ToolTip);button.Click+=async (_,_)=>await NavigateDestination(group);
            Canvas.SetLeft(button,position.X);Canvas.SetTop(button,position.Y);EdgeIndicators.Children.Add(button);
        }
        var remainder=outside.Where(g=>positions.All(p=>p.Group.Id!=g.Id)).ToArray();
        if(remainder.Length>0)
        {
            var button=new Button { Content=Strings.Get("OtherLocations")+" · "+remainder.Sum(g=>g.Items.Count),Height=30,MaxWidth=Math.Max(120,Atlas.ActualWidth-100),Padding=new(8,3,8,3),Margin=new(0) };
            AutomationProperties.SetName(button,Strings.Get("OtherLocations"));
            button.Click+=(_,_)=> { var menu=new ContextMenu(); foreach(var group in remainder) { var item=new MenuItem { Header=(group.Name?.Display(App.Settings.Language) ?? Strings.Get("OtherLocations"))+" · "+group.Items.Count };item.Click+=async (_,_)=>await NavigateDestination(group);menu.Items.Add(item); } button.ContextMenu=menu;menu.PlacementTarget=button;menu.IsOpen=true; };
            Canvas.SetLeft(button,8);Canvas.SetTop(button,Math.Max(4,Atlas.ActualHeight-100));EdgeIndicators.Children.Add(button);
        }
        BackLocationButton.Visibility=Atlas.CanGoBack?Visibility.Visible:Visibility.Collapsed;
    }
    private async Task RefreshLiveLibrary()
    {
        var selected=(MediaGrid.SelectedItem as MediaViewModel)?.Item.Id;
        var visible=FilteredLibrary();
        var pending=ViewModel.ShowItems(visible,Strings.Get(sidebarKey is "NoGps" or "WithGps" ? sidebarKey : "AllMedia"),ViewModel.PageIndex);
        var item=ViewModel.VisibleItems.FirstOrDefault(m=>m.Item.Id==selected);
        if(item!=null && selectedMedia.Ids.Count==0)MediaGrid.SelectedItem=item;
        await pending;
    }
    private async Task ShowSelection(IEnumerable<MediaItem> items,string title,string? selected,bool loadThumbnails=true)
    {
        RefreshActiveScope();
        var scope = ViewModel.IsImportedSource ? ViewModel.ScopeItems : ViewModel.Items;
        if(!ReferenceEquals(items,scope))
        {
            var alive=scope.Select(m=>m.Id).ToHashSet(MediaItemIdComparer.Instance);
            items=items.Where(m=>alive.Contains(m.Id));
        }
        var show=ViewModel.ShowItems(items,title,loadThumbnails:loadThumbnails);
        var index=selected==null?-1:SelectionIndex(selected);
        if(index>=120)
        {
            var requested=ViewModel.Selection;
            await show;
            if(!ReferenceEquals(requested,ViewModel.Selection))return;
            show=ViewModel.ShowPage(index/120,loadThumbnails);
        }
        var item=selected==null?null:ViewModel.VisibleItems.FirstOrDefault(m=>m.Item.Id==selected);
        if(item!=null) { if(selectedMedia.Ids.Count==0)MediaGrid.SelectedItem=item;MediaGrid.ScrollIntoView(item); }
        await show;RefreshCopyActions();
    }
    private int SelectionIndex(string id)
    {
        for(var index=0;index<ViewModel.Selection.Count;index++)
            if(MediaItemIdComparer.Instance.Equals(ViewModel.Selection[index].Id,id))return index;
        return -1;
    }
    internal async Task NavigateToMedia(MediaItem media)
    {
        var imported=ViewModel.IsImportedSource;
        var scope=imported?ViewModel.ScopeItems:ViewModel.Items;
        if(!scope.Any(m=>MediaItemIdComparer.Instance.Equals(m.Id,media.Id)))return;
        ShowSidebar();
        if(!imported && ViewModel.Selection.Count==ViewModel.Items.Count) { sidebarPlace=null;sidebarKey="AllMedia";ViewModel.RefreshTitle(Strings.Get("AllMedia")); }
        if(!media.HasLocation) {
            if(SelectionIndex(media.Id)<0)await ShowNavigationScope(media.Id);
            else await ShowSelection(ViewModel.Selection.ToArray(),ViewModel.SidebarTitle,media.Id);
            if(imported && SelectionIndex(media.Id)<0)return;
            Atlas.Highlight(media);ViewModel.Status=Strings.Get("NoGpsNavigation");return;
        }
        Atlas.NavigateMedia(media);
        var index=SelectionIndex(media.Id);
        if(index<0)await ShowNavigationScope(media.Id);
        else
        {
            var requested=ViewModel.Selection;
            if(index/120!=ViewModel.PageIndex)await ViewModel.ShowPage(index/120);
            if(!ReferenceEquals(requested,ViewModel.Selection))return;
            if(ViewModel.VisibleItems.FirstOrDefault(m=>m.Item.Id==media.Id) is not { } model)return;
            MediaGrid.SelectedItem=model;MediaGrid.ScrollIntoView(model);
        }
        if(imported && SelectionIndex(media.Id)<0)return;
        Atlas.Highlight(media);ViewModel.Status=Strings.Get("GoToLocation")+": "+media.Name;UpdateIndicators();
    }
    private Task ShowNavigationScope(string mediaId)
    {
        sidebarPlace=null;
        if(ViewModel.IsImportedSource)return ShowSelection(ViewModel.ScopeItems,ImportedScopeTitle(),mediaId);
        sidebarKey="AllMedia";
        return ShowSelection(ViewModel.Items,Strings.Get("AllMedia"),mediaId);
    }
    internal async Task NavigateDestination(OffscreenGroup group)
    {
        var scope=ViewModel.IsImportedSource?ViewModel.ScopeItems:ViewModel.Items;
        var alive=scope.Select(m=>m.Id).ToHashSet(MediaItemIdComparer.Instance);
        var members=group.Items.Where(m=>alive.Contains(m.Id)).ToArray();if(members.Length==0)return;
        Atlas.NavigateGroup(members);sidebarPlace=new(members);ShowSidebar();
        await ShowSelection(members,group.Name?.Display(App.Settings.Language) ?? Strings.Get("OtherLocations"),Atlas.SelectedMediaId);UpdateIndicators();
    }
    private async void BackLocation_Click(object sender,RoutedEventArgs e) => await GoBackLocation();
    internal async Task<bool> GoBackLocation()
    {
        if(!Atlas.Back())return false;
        if(sidebarHistory.TryBack(out var previous)) { sidebarPlace=previous.Place;sidebarKey=previous.Key;await ShowSelection(previous.Items,previous.Items.Length==ViewModel.Items.Count?Strings.Get("AllMedia"):previous.Place==null?Strings.Get(previous.Key):Atlas.Describe(previous.Place.Latitude,previous.Place.Longitude),previous.Selected); }
        if(!ViewModel.Items.Any(m=>MediaItemIdComparer.Instance.Equals(m.Id,Atlas.SelectedMediaId)))Atlas.Highlight(null);
        UpdateIndicators();return true;
    }
    private async void Media_DoubleClick(object sender,MouseButtonEventArgs e)
    {
        if(e.OriginalSource is DependencyObject origin)
            for(var node=origin;node!=null;node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))
                if(node is Button)return;
        if(e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(MediaGrid,source) is ListBoxItem { DataContext:MediaViewModel media }) { e.Handled=true;await NavigateToMedia(media.Item); }
    }
    private async void Media_KeyDown(object sender,KeyEventArgs e)
    {
        if(e.OriginalSource is Button && e.Key==Key.Enter)return;
        if(HandleSelectionKey(e))return;
        if(e.Key==Key.Enter && ActiveLibraryMedia() is { } media) { e.Handled=true;await NavigateToMedia(media.Item); }
        else if(e.Key==Key.F4) { e.Handled=true;OpenPreview_Click(sender,new()); }
    }
    private async void Sort_Click(object sender,RoutedEventArgs e) { ViewModel.SortNewest=!ViewModel.SortNewest;AdaptMainLayout();await ShowSelection(ViewModel.Selection.ToArray(),ViewModel.SidebarTitle,Atlas.SelectedMediaId); }
    private async void OpenPreview_Click(object sender,RoutedEventArgs e)
    {
        if(ActiveLibraryMedia() is not { } media) { ViewModel.Status=Strings.Get("SelectMedia");return; }
        if(media.Item.IsImported && SelectionIndex(media.Item.Id)<0)return;
        var window=DialogLayout.Window(this,"OpenPreview",1000,760,out var panel);
        var controls=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(controls,Dock.Bottom);panel.Children.Add(controls);
        var close=DialogLayout.Button("Close",window.Close);close.IsCancel=true;
        var label=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new(4,4,4,12) };DockPanel.SetDock(label,Dock.Top);panel.Children.Add(label);
        var image=new Image { Stretch=Stretch.Uniform };panel.Children.Add(image);
        var closed=false;
        CancellationTokenSource? cancellation=null;
        async Task Display(MediaItem item)
        {
            cancellation?.Cancel();cancellation?.Dispose();cancellation=new();var token=cancellation.Token;
            label.Text=item.Name+(item.Kind=="Video"?" · "+Strings.Get("VideoFramePreview"):"");
            image.Source=null;
            var source=await ViewModel.Previews.GetAsync(item,false,token);
            if(!closed && !token.IsCancellationRequested)
            {
                image.Source=source;
                if(source==null)label.Text=item.Name+" - "+(item.IsImported?OriginalFeedback(item):Strings.Get("PreviewUnavailable"));
            }
        }
        if(media.Item.IsImported)
        {
            importedPreviewWindow?.Close();importedPreviewWindow=window;
            var items=ViewModel.Selection;
            var position=SelectionIndex(media.Item.Id);
            var previous=DialogLayout.Button("CollectionPreviousOriginal",()=>{});
            var next=DialogLayout.Button("CollectionNextOriginal",()=>{});
            void SetButtons() { previous.IsEnabled=position>0;next.IsEnabled=position<items.Count-1; }
            async Task Move(int offset)
            {
                var target=position+offset;
                if(target<0 || target>=items.Count)return;
                position=target;SetButtons();await Display(items[position]);
            }
            previous.Click+=async (_,_)=>await Move(-1);next.Click+=async (_,_)=>await Move(1);
            window.PreviewKeyDown+=async (_,key)=>
            {
                if(key.Key is Key.Left or Key.Right) {key.Handled=true;await Move(key.Key==Key.Left?-1:1);}
            };
            SetButtons();controls.Children.Add(previous);controls.Children.Add(next);
        }
        controls.Children.Add(close);
        window.Closed+=(_,_)=>
        {
            closed=true;cancellation?.Cancel();cancellation?.Dispose();image.Source=null;window.Content=null;
            if(importedPreviewWindow==window)importedPreviewWindow=null;
        };
        window.Show();await Display(media.Item);
    }
}
