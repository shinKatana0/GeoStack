// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
namespace GeoStack.App;

public partial class MainWindow
{
    // Ordinary opt-in workflow verification, not a startup hook or profiler. OS counters are sampled externally.
    internal async Task VerifyMemoryWorkflow()
    {
        var root=Path.GetFullPath(Path.Combine(App.DataDirectory,"..",".."));
        if(!root.EndsWith("\\.local\\winnext",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Owned disposable profile required");
        Width=1360;Height=880;
        var records=new List<object>();var clock=Stopwatch.StartNew();
        async Task Phase(string name,int cycle=0)
        {
            var record=new {Name=name,Cycle=cycle,ElapsedSeconds=clock.Elapsed.TotalSeconds,Utc=DateTime.UtcNow,
                ManagedLiveEstimate=GC.GetTotalMemory(false),ManagedCommitted=GC.GetGCMemoryInfo().TotalCommittedBytes,
                PreviewEntries=ViewModel.Previews.MemoryEntries,PreviewBytes=ViewModel.Previews.MemoryBytes,
                Atlas=Atlas.ResourceSnapshot(),LastRenderMilliseconds=Atlas.LastRenderMilliseconds};
            records.Add(record);
            File.WriteAllText(Path.Combine(App.DataDirectory,"memory-phase.json"),JsonSerializer.Serialize(record));
            await Task.Delay(15000);
        }
        await AtlasReady;await libraryInitialized.Task;await Phase("empty-idle");
        await ScanFolder(Path.Combine(root,"memory-fixtures","3"));await Phase("three-photos");
        await ScanFolder(Path.Combine(root,"memory-fixtures","100"));await Phase("library-103");
        var photos=ViewModel.Items.OrderBy(m=>m.Path,StringComparer.Ordinal).Take(32).ToArray();
        for(int cycle=1;cycle<=6;cycle++)
        {
            foreach(var photo in photos)
            {
                await ViewModel.ShowItems([photo],Strings.Get("Library"));MediaGrid.SelectedIndex=0;
                OpenPreview_Click(this,new());await Task.Delay(80);
                await ViewModel.Previews.GetAsync(photo.Path);
                foreach(var preview in Application.Current.Windows.OfType<Window>().Where(w=>w!=this && w.Title==Strings.Get("OpenPreview")).ToArray())preview.Close();
            }
            await Phase("previews",cycle);
            foreach(var pose in new[]{(47.3782,8.5402,15),(47.38,8.545,14),(52.23,21.01,10),(20d,0d,2)})
            {Atlas.SetComparisonCamera(pose.Item1,pose.Item2,pose.Item3);await Task.Delay(1600);}
            for(int i=0;i<5;i++){Library_Click(this,new());await Task.Delay(150);Sidebar_Click(this,new());await Task.Delay(150);}
            await ViewModel.ShowItems(ViewModel.Items,Strings.Get("Library"));
            await Phase("return-idle",cycle);
        }
        File.WriteAllText(Path.Combine(App.DataDirectory,"memory-workflow.json"),JsonSerializer.Serialize(records,new JsonSerializerOptions{WriteIndented=true}));
    }
}
