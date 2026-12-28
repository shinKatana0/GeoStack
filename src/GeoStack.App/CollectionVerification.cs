// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeoStack.Core;

namespace GeoStack.App;

public partial class MainWindow
{
    internal async Task VerifyCollections(string planPath)
    {
        if(!App.DataDirectory.Contains("\\.local\\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Isolated synthetic profile required");
        await libraryInitialized.Task;using var plan=JsonDocument.Parse(File.ReadAllText(planPath));
        var root=Path.GetFullPath(plan.RootElement.GetProperty("SyntheticRoot").GetString()!);if(!root.Contains("\\.local\\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Synthetic input root required");
        string Scoped(string value){var full=Path.GetFullPath(value);if(!full.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Input outside synthetic root");return full;}
        static string? Str(JsonElement step,string name)=>step.TryGetProperty(name,out var v)&&v.ValueKind!=JsonValueKind.Null?v.GetString():null;
        static void Require(bool ok,string message){if(!ok)throw new IOException(message);}
        var rows=new List<object>();var index=0;
        foreach(var step in plan.RootElement.GetProperty("Steps").EnumerateArray())
        {
            var action=step.GetProperty("Action").GetString();string? decision=null,originalStatus=null;
            if(action=="import")
            {
                var result=await OpenCollectionAsync(Scoped(step.GetProperty("Path").GetString()!));decision=result.Decision.ToString();
                if(Str(step,"ExpectedDecision") is { } wanted)Require(decision==wanted,$"Import decision {decision} != {wanted}");
            }
            else if(action=="source")await SwitchCollectionSourceAsync(Str(step,"CollectionId"));
            else if(action=="filter")
            {
                var filter=Str(step,"Filter");var button=filter=="WithGps"?WithGpsButton:filter=="NoGps"?NoGpsButton:AllButton;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);await placesRefresh;
            }
            else if(action=="scan")await ScanFolder(Scoped(step.GetProperty("Path").GetString()!));
            else if(action=="open")
            {
                var recordId=Str(step,"RecordId");var name=Str(step,"Name");var item=ViewModel.Items.Single(m=>recordId!=null?m.Imported?.RecordId==recordId:m.Name==name);
                if(ViewModel.IsImportedSource)Require(SelectionIndex(item.Id)>=0,"Target original is outside the visible selection");
                else {sidebarKey="AllMedia";sidebarPlace=null;await ShowSelection(ViewModel.Items,ViewModel.SidebarTitle,item.Id);}
                await NavigateToMedia(item);
                var vm=ViewModel.VisibleItems.Single(m=>m.Item.Id==item.Id);MediaGrid.SelectedItem=vm;selectedMedia.Set(item.Id,true);RestoreGridSelection();
                var image=await ViewModel.Previews.GetAsync(item);originalStatus=item.IsImported?ViewModel.Previews.BindingStatus(item).ToString():image!=null?"LocalOriginal":"Unavailable";
                if(Str(step,"ExpectedStatus") is { } wanted)Require(originalStatus==wanted,$"Original status {originalStatus} != {wanted}");
                if(item.IsImported)Require((originalStatus=="Verified")== (image!=null),"Verified original preview differs from binding");
                var before=OwnedWindows.Cast<Window>().ToHashSet();OpenPreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var opened=OwnedWindows.Cast<Window>().Where(w=>!before.Contains(w)).ToArray();
                foreach(var owned in opened)
                {
                    for(var attempt=0;attempt<100;attempt++)
                    {
                        if(owned.Content is Panel content && (content.Children.OfType<Image>().Any(i=>i.Source!=null)||content.Children.OfType<TextBlock>().Any(t=>t.Text.Contains(OriginalFeedback(item),StringComparison.Ordinal))))break;
                        await Task.Delay(50);
                    }
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);owned.UpdateLayout();
                    if(owned.Content is Panel dialogPanel && image==null)Require(dialogPanel.Children.OfType<TextBlock>().Any(t=>t.Text.Contains(OriginalFeedback(item),StringComparison.Ordinal)),"Unavailable original dialog feedback missing");
                    var originalCapture=new RenderTargetBitmap(Math.Max(1,(int)owned.ActualWidth),Math.Max(1,(int)owned.ActualHeight),96,96,PixelFormats.Pbgra32);originalCapture.Render(owned);using(var output=File.Create(Path.Combine(App.DataDirectory,$"collection-original-{index:D2}.png"))){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(originalCapture));encoder.Save(output);}
                    owned.Close();
                }
            }
            else if(action=="replace")
            {
                var original=Scoped(step.GetProperty("Original").GetString()!);var replacement=Scoped(step.GetProperty("Replacement").GetString()!);var stamp=File.GetLastWriteTimeUtc(original);File.Copy(replacement,original,true);File.SetLastWriteTimeUtc(original,stamp);
            }
            else if(action=="readonly")
            {
                Require(ViewModel.IsImportedSource,"Expected imported source");selectedMedia.All(ViewModel.Items.Select(m=>m.Id));RestoreGridSelection();Copy_Click(this,new());Require(!OwnedWindows.OfType<CopyWindow>().Any(),"Imported copy route opened organization UI");
                await RemoveMediaBatch(ViewModel.Items);Require(!RemoveSelectedButton.IsEnabled&&!CopyButton.IsEnabled,"Imported organization action enabled");
                try{await ViewModel.RemoveManyFromLibraryAsync(ViewModel.Items);throw new IOException("Imported local exclusion route accepted");}catch(InvalidOperationException){}
            }
            else if(action=="remove")
            {
                var id=Str(step,"CollectionId")??ViewModel.ActiveCollectionId!;ViewModel.Collections.Remove(id);if(ViewModel.ActiveCollectionId==id)await SwitchCollectionSourceAsync(null);RefreshSources();
            }
            else if(!await VerifyCollectionFilterStep(action,step))throw new IOException("Unknown collection verification action");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(step.TryGetProperty("ExpectedCount",out var count))Require(ViewModel.Selection.Count==count.GetInt32(),"Visible filtered membership count mismatch");
            if(step.TryGetProperty("ExpectedRecordIds",out var expected))Require(ViewModel.Items.Select(m=>m.Imported?.RecordId).ToHashSet(StringComparer.Ordinal).SetEquals(expected.EnumerateArray().Select(x=>x.GetString())),"Exact imported membership mismatch");
            if(step.TryGetProperty("ExpectedMapCount",out var mapCount))Require(Atlas.Items.Count(m=>m.HasLocation)==mapCount.GetInt32(),"Map source/filter mismatch");
            if(step.TryGetProperty("VisibleIds",out var ids))
            {
                var wanted=ids.EnumerateArray().Select(value=>value.GetString()).ToHashSet(StringComparer.Ordinal);
                Require(ViewModel.Selection.Select(item=>item.Imported?.RecordId).ToHashSet(StringComparer.Ordinal).SetEquals(wanted),"Visible filter identities differ");
                Require(Atlas.Items.Select(item=>item.Imported?.RecordId).ToHashSet(StringComparer.Ordinal).SetEquals(wanted),"Map and library filter identities differ");
            }
            if(step.TryGetProperty("Restrictions",out var restrictions))Require(ActiveCollectionRestrictionCount==restrictions.GetInt32(),"Unexpected active filter count");
            if(step.TryGetProperty("Hint",out var hint))Require(CollectionFilterHint.Text==Strings.Get(hint.GetString()!),"Filter feedback missing");
            var detail=action!="filter-performance";
            string? capture=null;
            if(detail)
            {
                var scale=step.TryGetProperty("Scale",out var rasterScale)&&rasterScale.GetDouble()==1.5?1.5:1;
                capture=Path.Combine(App.DataDirectory,$"collection-step-{index:D2}.png");
                FeatureVerification.Snapshot(this,capture,scale);
            }
            index++;
            rows.Add(new{Action=action,Decision=decision,OriginalStatus=originalStatus,ViewModel.ActiveCollectionId,Items=detail?ViewModel.Items.Select(m=>new{m.Name,m.Id,Path=m.Path,m.HasLocation,Identity=m.Identity.ToString()}).ToArray():null,Visible=ViewModel.Selection.Count,Map=Atlas.Items.Count(m=>m.HasLocation),Counters=ViewModel.Counters,Collections=ViewModel.Collections.List(),Capture=capture});
        }
        File.WriteAllText(Path.Combine(App.DataDirectory,"collection-verification.json"),JsonSerializer.Serialize(new{Status="PASS",Scope="Routed WPF application actions and production importer/resolver; physical input NOT_TESTED",Rows=rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
