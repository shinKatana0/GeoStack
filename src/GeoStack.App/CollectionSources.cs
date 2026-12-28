// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GeoStack.Core;
using Microsoft.Win32;

namespace GeoStack.App;

public partial class MainWindow
{
    private sealed record SourceChoice(string? Id,string Title){public override string ToString()=>Title;}
    private bool replacingSources,closeAfterCollection;
    private CancellationTokenSource? collectionCancellation;
    internal async Task OpenStartupCollection(string path)
    {
        await libraryInitialized.Task;
        try{await OpenCollectionAsync(path);}
        catch(OperationCanceledException){ViewModel.Status=Strings.Get("Cancelled");}
    }
    private void InitializeCollectionSources()
    {
        ViewModel.PropertyChanged+=(_,args)=>
        {
            if(args.PropertyName is nameof(MainViewModel.CanScan) or nameof(MainViewModel.IsImportedSource))RefreshCollectionControls();
        };
        RefreshSources();RefreshCollectionControls();
    }
    private void RefreshCollectionControls()
    {
        SourcePicker.IsEnabled=ViewModel.CanChangeSource;OpenCollectionButton.IsEnabled=ViewModel.CanChangeSource;
        RemoveCollectionButton.IsEnabled=ViewModel.IsImportedSource&&ViewModel.CanChangeSource;
        RemoveCollectionButton.Visibility=ViewModel.IsImportedSource?Visibility.Visible:Visibility.Collapsed;
        CancelCollectionButton.Visibility=ViewModel.IsCollectionImporting?Visibility.Visible:Visibility.Collapsed;
        OpenPreviewButton.Content=Strings.Get(ViewModel.IsImportedSource?"OpenVerifiedOriginal":ActualHeight<800?"PreviewCompact":"OpenPreview");
        RefreshCollectionFilterActions();
    }
    private void LocalizeCollectionSources()
    {
        OpenCollectionButton.Content=Strings.Get("OpenCollection");RemoveCollectionButton.Content=Strings.Get("RemoveCollection");CancelCollectionButton.Content=Strings.Get("Cancel");
        SourcePicker.ToolTip=Strings.Get("CollectionSources");CollectionFilters.Localize();RefreshSources();RefreshCollectionControls();
    }
    private void RefreshSources()
    {
        replacingSources=true;try
        {
            SourcePicker.ItemsSource=new[]{new SourceChoice(null,Strings.Get("StandaloneLibrary"))}.Concat(ViewModel.Collections.List().Select(h=>new SourceChoice(h.CollectionId,$"{h.DisplayName} · r{h.Revision} · {h.CollectionId[..8]}"))).ToArray();
            SourcePicker.SelectedItem=SourcePicker.Items.Cast<SourceChoice>().FirstOrDefault(s=>s.Id==ViewModel.ActiveCollectionId);
        }finally{replacingSources=false;}
    }
    private async void SourcePicker_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(replacingSources||SourcePicker.SelectedItem is not SourceChoice source)return;
        try{await SwitchCollectionSourceAsync(source.Id);}catch(Exception ex)when(ex is IOException or InvalidOperationException){ViewModel.Status=Strings.Get("CollectionFailed")+": "+ex.Message;RefreshSources();}
    }
    internal async Task SwitchCollectionSourceAsync(string? collectionId)
    {
        HideCollectionFilters();ResetImportedNavigation();sidebarKey="AllMedia";
        placesCancellation?.Cancel();places=null;outside=[];EdgeIndicators.Children.Clear();
        Atlas.AllowImportedMarkerPreviews = true;
        await ViewModel.SwitchSourceAsync(collectionId);
        CollectionFilters.SetSnapshot(ViewModel.FilterIndex);
        await ShowSelection(FilteredLibrary(),collectionId==null?Strings.Get("AllMedia"):ImportedScopeTitle(),null);await placesRefresh;
        if(collectionId!=null)Atlas.FitLocations();
        ShowSidebar();RefreshSources();RefreshCopyActions();RefreshCollectionControls();
    }
    private IReadOnlyList<MediaItem> ActiveMapItems()=>ViewModel.IsImportedSource?ViewModel.ScopeItems:FilteredLibrary().ToArray();
    private void RefreshActiveScope(bool filtersChanged = false)
    {
        var gps = SidebarGpsFilter;
        if(ViewModel.IsImportedSource)
        {
            if(filtersChanged || ViewModel.GpsFilter!=gps) EvaluateCollectionScope(gps);
        }
        else ViewModel.SetGpsFilter(gps);
        var scope = ActiveMapItems();
        if(ReferenceEquals(Atlas.Items,scope))return;
        Atlas.Items=scope;placesCancellation?.Cancel();places=null;outside=[];EdgeIndicators.Children.Clear();placesRefresh=RebuildPlaces();
    }
    private async void OpenCollection_Click(object sender,RoutedEventArgs e)
    {
        if(!ViewModel.CanChangeSource)return;var picker=new OpenFileDialog{Title=Strings.Get("OpenCollection"),Filter="Collection (*.zip)|*.zip",CheckFileExists=true,Multiselect=false};
        if(picker.ShowDialog(this)!=true)return;
        try{await OpenCollectionAsync(picker.FileName);}catch(Exception ex)when(ex is IOException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException){ViewModel.Status=ex is OperationCanceledException?Strings.Get("Cancelled"):Strings.Get("CollectionFailed")+": "+ex.Message;}
    }
    public async Task<CollectionImportResult> OpenCollectionAsync(string path,CancellationToken cancellationToken=default)
    {
        if(!ViewModel.CanChangeSource)throw new InvalidOperationException("Library is busy");collectionCancellation=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            ViewModel.Status=Strings.Get("CollectionImporting");var progress=new Progress<CollectionProgress>(p=>ViewModel.Status=$"{Strings.Get("CollectionImporting")} · {p.Completed:N0}/{p.Total:N0}");
            var result=await ViewModel.ImportCollectionAsync(path,progress,collectionCancellation.Token);
            if(result.Decision is CollectionImportDecision.AcceptNew or CollectionImportDecision.AcceptReplace or CollectionImportDecision.Noop)
            {
                var alreadyActive = ViewModel.ActiveCollectionId == result.Head.CollectionId;
                var resetsFilters = alreadyActive && result.Decision == CollectionImportDecision.AcceptReplace && ActiveCollectionRestrictionCount > 0;
                if(!closeAfterCollection && (!alreadyActive || ViewModel.FilterIndex?.SnapshotId != result.Head.SnapshotId))
                    await SwitchCollectionSourceAsync(result.Head.CollectionId);
                var status = Strings.Get(result.Decision==CollectionImportDecision.Noop?"CollectionUnchanged":result.CleanupPending?"CollectionCleanupPending":"CollectionImported");
                ViewModel.Status = resetsFilters ? $"{status} · {Strings.Get("CollectionFiltersResetForUpdate")}" : status;
            }
            else ViewModel.Status=Strings.Get("CollectionRejected")+": "+result.Decision;
            RefreshSources();return result;
        }
        finally{collectionCancellation.Dispose();collectionCancellation=null;RefreshCollectionControls();if(closeAfterCollection)_=Dispatcher.BeginInvoke(Close);}
    }
    private void CancelCollection_Click(object sender,RoutedEventArgs e)=>collectionCancellation?.Cancel();
    private async void RemoveCollection_Click(object sender,RoutedEventArgs e)
    {
        if(!ViewModel.IsImportedSource||!ViewModel.CanChangeSource)return;
        if(MessageBox.Show(this,Strings.Get("RemoveCollectionConfirm"),Strings.Get("RemoveCollection"),MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        var id=ViewModel.ActiveCollectionId!;try{await Task.Run(()=>ViewModel.Collections.Remove(id));await SwitchCollectionSourceAsync(null);ViewModel.Status=Strings.Get("CollectionRemoved");}catch(IOException ex){ViewModel.Status=Strings.Get("CollectionFailed")+": "+ex.Message;}
    }
    private string OriginalFeedback(MediaItem item)=>Strings.Get(ViewModel.Previews.BindingStatus(item) switch{OriginalStatus.ContentMismatch=>"OriginalChanged",OriginalStatus.Unverifiable=>"OriginalUnverifiable",_=>"SourceMissing"});
}
