// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.Text.Json;
using System.Windows;
using GeoStack.Core;
namespace GeoStack.App;
public partial class MainWindow
{
    internal async Task VerifyWindows056(bool acquire)
    {
        if(!Path.GetFullPath(App.DataDirectory).Contains("\\.local\\winnext\\",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Owned Windows-next profile required");
        await AtlasReady;await libraryInitialized.Task;var evidence=Path.Combine(App.DataDirectory,"evidence");Directory.CreateDirectory(evidence);
        var fixture=Path.Combine(Path.GetFullPath(Path.Combine(App.DataDirectory,"..","..")),"download-fixture");
        var originalHashes=Directory.GetFiles(fixture).ToDictionary(p=>p,p=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))));
        await ScanFolder(fixture);if(ViewModel.Items.Count!=1 || !ViewModel.Items[0].HasLocation)throw new InvalidOperationException("One synthetic Zurich GPS fixture required");
        var snapshots=new List<string>();
        foreach(var language in new[]{"en-US","ru-RU"})foreach(var theme in new[]{"Light","Dark","System"})
        {
            ApplySettings(language,theme);
            var surface=Application.Current.Resources["Surface"];App.ApplyTheme();
            if(!ReferenceEquals(surface,Application.Current.Resources["Surface"]))throw new InvalidOperationException("Unchanged theme recreated its shared brushes");
            var manager=new MapManagerWindow(this,Atlas);manager.Show();await Task.Delay(100);
            FeatureVerification.Snapshot(manager,Path.Combine(evidence,$"maps-{language}-{theme}.png"));
            var dialog=new MapDownloadsWindow(this,manager);dialog.Show();
            for(int i=0;i<600 && dialog.Rows.Count==0;i++)await Task.Delay(100);
            if(dialog.Rows.Count==0)throw new InvalidOperationException("Map proposal not ready");
            var selected=dialog.Rows.Select(r=>r.Selected).ToArray();
            foreach(var row in dialog.Rows)row.Selected=false;
            if(dialog.SelectionSnapshot.Enabled)throw new InvalidOperationException("Empty selection can download");
            var emptySummary=dialog.SelectionSnapshot.Summary;
            if(dialog.Rows.FirstOrDefault(r=>r.CanSelect) is {} selectable)
            {
                selectable.Selected=true;
                if(!dialog.SelectionSnapshot.Enabled || dialog.SelectionSnapshot.Summary==emptySummary)throw new InvalidOperationException("Selection budget did not update");
            }
            for(int i=0;i<selected.Length;i++)dialog.Rows[i].Selected=selected[i];
            dialog.Width=800;dialog.Height=600;await Task.Delay(200);
            foreach(var scale in new[]{1d,1.25,1.5}){var name=$"proposal-{language}-{theme}-{scale:F2}.png";FeatureVerification.Snapshot(dialog,Path.Combine(evidence,name),scale);snapshots.Add(name);}
            dialog.Close();manager.Close();
        }
        long? sourceBytes=null;string actual="NOT_TESTED";
        if(acquire)
        {
            var dialog=new MapDownloadsWindow(this,this);dialog.Show();
            for(int i=0;i<600 && dialog.Rows.Count==0;i++)await Task.Delay(100);
            foreach(var row in dialog.Rows)row.Selected=!row.Area.IsContext && !row.Area.Installed;
            var chosen=dialog.Rows.Where(r=>r.Selected).ToArray();
            if(chosen.Length!=1 || chosen[0].Area.MaximumInstalledBytes>1024L*1024*1024)throw new InvalidOperationException("Owner-approved bounded download budget exceeded");
            // This explicit command-line check is launched only after owner authorization; normal UI always confirms.
            await dialog.DownloadSelected(false);dialog.Close();
            var map=Atlas.Tiles.Catalog.Packages.Single(m=>m.Id==chosen[0].Area.Id);
            var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(map.Path)!,"manifest.json")));
            sourceBytes=manifest.RootElement.GetProperty("SourceBytes").GetInt64();if(sourceBytes>128L*1024*1024)throw new InvalidOperationException("Network bound exceeded");
            Atlas.SetComparisonCamera(47.3782,8.5402,15);await Task.Delay(2500);
            if(!Atlas.AtlasPilot!.LastRasterVisible)throw new InvalidOperationException("Installed detail not rendered");
            var plan=LibraryMapPlanner.Build(ViewModel.Items,Atlas.Tiles.Catalog.Packages,App.LocationResolver.Resolve,default,validateTile:MapProbe.CanDecode);
            if(plan.Areas.Any(a=>!a.Installed))throw new InvalidOperationException("Installed detail proposed again");
            actual="PASS";FeatureVerification.Snapshot(this,Path.Combine(evidence,"downloaded-zurich.png"));
        }
        var installed=Atlas.Tiles.Catalog.Packages.FirstOrDefault(m=>m.Available && m.MaxZoom>=15 && m.CoversBounds(15,47.3782,8.5402));
        if(installed!=null)
        {
            Atlas.Tiles.Catalog.Preferred=installed.Id;Atlas.Tiles.Catalog.Save();
            foreach(var language in new[]{"en-US","ru-RU"})foreach(var theme in new[]{"Light","Dark","System"})
            {
                ApplySettings(language,theme);Atlas.SetComparisonCamera(47.3782,8.5402,15);await Task.Delay(2500);
                if(!Atlas.AtlasPilot!.LastRasterVisible)throw new InvalidOperationException("Installed themed detail not rendered");
            }
            var plan=LibraryMapPlanner.Build(ViewModel.Items,Atlas.Tiles.Catalog.Packages,App.LocationResolver.Resolve,default,validateTile:MapProbe.CanDecode);
            if(plan.Areas.Any(a=>!a.Installed))throw new InvalidOperationException("Persisted installed detail proposed again");
        }
        if(originalHashes.Any(p=>p.Value!=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p.Key)))))throw new InvalidOperationException("Synthetic source changed");
        File.WriteAllText(Path.Combine(evidence,"windows056.json"),JsonSerializer.Serialize(new{ProposalUi="PASS",SelectionBudget="PASS",InstalledDetail=installed!=null?"PASS":"NOT_TESTED",RealProvider=actual,SourceBytes=sourceBytes,Snapshots=snapshots,Scaling="RenderTargetBitmap at 100/125/150 percent; physical OS display scaling NOT_TESTED",OriginalMediaUnmodified=true},new JsonSerializerOptions{WriteIndented=true}));
    }
}
