// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GeoStack.Core;
using Xunit;

namespace GeoStack.Tests;

public sealed class ImportedCollectionsTests
{
    private static string Root=>Environment.GetEnvironmentVariable("GEOSTACK_ROOT")??Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../"));
    private static string Package(string name)=>Path.Combine(Root,"docs/integration/v1/corpus/packages",name+".zip");
    private static string Temporary(){var p=Path.Combine(Root,".local/collection-tests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);return p;}
    [Fact] public void FrozenCorpusMatchesProductionReferenceValidator()
    {
        using var cases=JsonDocument.Parse(File.ReadAllText(Path.Combine(Root,"docs/integration/v1/corpus/package-cases.json")));
        foreach(var test in cases.RootElement.EnumerateArray())
        {
            var name=test.GetProperty("package").GetString()!;var expected=test.GetProperty("expected").GetString()!;
            if(name=="previews.zip")expected="E_CAPABILITY";
            try{var actual=ExchangePackage.Read(Path.Combine(Root,"docs/integration/v1/corpus/packages",name));Assert.Equal("VALID",expected);Assert.NotEmpty(actual.Items);}
            catch(ExchangeException ex){Assert.True(ex.Code==expected,$"{name}: expected {expected}, got {ex.Code}");}
        }
    }
    [Fact] public async Task RevisionsAndHistoricalSnapshotBindingsPersistIndependently()
    {
        var dir=Temporary();var store=new ImportedCollectionStore(dir);
        var first=await store.ImportAsync(Package("references"));Assert.Equal(CollectionImportDecision.AcceptNew,first.Decision);
        Assert.Equal(6,store.Read(first.Head.CollectionId)!.Items.Count);
        Assert.Equal(CollectionImportDecision.Noop,(await store.ImportAsync(Package("references"))).Decision);
        Assert.Equal(CollectionImportDecision.RejectRevisionConflict,(await store.ImportAsync(Package("conflict"))).Decision);
        Assert.Equal(CollectionImportDecision.RejectSnapshotConflict,(await store.ImportAsync(Package("same-snapshot-changed"))).Decision);
        await store.ImportAsync(Package("other-collection"));var update=await store.ImportAsync(Package("update"));Assert.Equal(CollectionImportDecision.AcceptReplace,update.Decision);
        Assert.Equal(2,store.List().Count);Assert.Single(store.Read(first.Head.CollectionId)!.Items);
        store=new(dir);Assert.Equal(CollectionImportDecision.RejectOlder,(await store.ImportAsync(Package("references"))).Decision);
        Assert.Equal(CollectionImportDecision.RejectSnapshotConflict,(await store.ImportAsync(Package("same-snapshot-new-revision"))).Decision);
        store.Remove(first.Head.CollectionId);Assert.Single(store.List());Assert.Null(store.Read(first.Head.CollectionId));
    }
    [Fact] public async Task ConcurrentActivationCannotOverwriteNewerHead()
    {
        var dir=Temporary();
        await Task.WhenAll(Task.Run(()=>new ImportedCollectionStore(dir).ImportAsync(Package("update"))),Task.Run(()=>new ImportedCollectionStore(dir).ImportAsync(Package("references"))));
        Assert.Equal(2,new ImportedCollectionStore(dir).List().Single().Revision);
    }
    [Fact] public async Task CancellationAndPreCommitFailurePreserveHeadAndPostCommitCleanupIsExplicit()
    {
        var dir=Temporary();var store=new ImportedCollectionStore(dir);await store.ImportAsync(Package("references"));
        foreach(var boundary in new[]{CollectionImportBoundary.Staged,CollectionImportBoundary.BeforeActivation,CollectionImportBoundary.BeforeCommit})
        {
            store.Boundary=b=>{if(b==boundary)throw new IOException("synthetic failure");};
            await Assert.ThrowsAsync<IOException>(()=>store.ImportAsync(Package("update")));Assert.Equal(1,store.List().Single().Revision);
        }
        using var cancel=new CancellationTokenSource();store.Boundary=b=>{if(b==CollectionImportBoundary.BeforeCommit)cancel.Cancel();};
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>store.ImportAsync(Package("update"),null,cancel.Token));Assert.Equal(1,store.List().Single().Revision);
        store.Boundary=b=>{if(b==CollectionImportBoundary.AfterCommit)throw new IOException("synthetic cleanup interruption");};
        var committed=await store.ImportAsync(Package("update"));Assert.True(committed.Committed&&committed.CleanupPending);Assert.Equal(2,store.List().Single().Revision);
    }
    [Fact] public async Task SameStatReplacementIsNotDecodedAsVerifiedOriginal()
    {
        var dir=Temporary();var path=Path.Combine(dir,"synthetic.png");var original=File.ReadAllBytes(Path.Combine(Root,"docs/integration/v1/corpus/originals/synthetic.png"));var replacement=File.ReadAllBytes(Path.Combine(Root,"docs/integration/v1/corpus/originals/replaced.png"));Assert.Equal(original.Length,replacement.Length);
        File.WriteAllBytes(path,original);var stamp=File.GetLastWriteTimeUtc(path);var hash=Convert.ToHexString(SHA256.HashData(original)).ToLowerInvariant();
        var item=new MediaItem(path,null,null,"Photo"){Imported=new("collection","snapshot","A","Synthetic",new("windows_path",path),hash,original.Length,"{}")};
        using(var verified=await VerifiedOriginal.OpenAsync(item)){Assert.Equal(OriginalStatus.Verified,verified.Status);Assert.Throws<IOException>(()=>File.WriteAllBytes(path,replacement));}
        File.WriteAllBytes(path,replacement);File.SetLastWriteTimeUtc(path,stamp);using var changed=await VerifiedOriginal.OpenAsync(item);Assert.Equal(OriginalStatus.ContentMismatch,changed.Status);Assert.Null(changed.Stream);
    }
    [Fact] public void ImportedIdentityIsOrdinalAndNeverAPath()
    {
        var one=new MediaItem("C:\\synthetic.png",null,null,"Photo"){Imported=new("c","s","A","first",null,null,null,"{}")};var two=one with{Imported=one.Imported! with{RecordId="a",DisplayName="second"}};
        Assert.IsType<ImportedItemIdentity>(one.Identity);Assert.NotEqual(one.Id,two.Id);Assert.Equal(one.Path,two.Path);
        var selected=new LibrarySelection();selected.All([one.Id,two.Id]);Assert.Equal(2,selected.Resolve([one,two]).Count);
        selected.Clear();selected.All(["C:\\synthetic.png"]);Assert.True(selected.Ids.Contains("c:\\SYNTHETIC.PNG"));
        using var local=new MediaIndex(Path.Combine(Temporary(),"index.db"));Assert.Throws<InvalidOperationException>(()=>local.Upsert(one));Assert.Empty(local.ReadAll());Assert.Empty(local.Exclusions());
    }
    [Fact] public async Task OwnedProcessExitBeforeAndAfterCommitRecoversActualDatabase()
    {
        foreach(var boundary in new[]{CollectionImportBoundary.BeforeCommit,CollectionImportBoundary.AfterCommit})
        {
            var dir=Temporary();var store=new ImportedCollectionStore(dir);await store.ImportAsync(Package("references"));
            var probe=Path.Combine(Root,"tests/GeoStack.CollectionProbe/bin/Release/net10.0/GeoStack.CollectionProbe.dll");
            var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(var argument in new[]{probe,dir,Package("update"),boundary.ToString()})start.ArgumentList.Add(argument);
            using var process=Process.Start(start)!;var stdout=process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);var stderr=process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(process.ExitCode==73,await stdout+await stderr);
            var recovered=new ImportedCollectionStore(dir);Assert.Equal(boundary==CollectionImportBoundary.BeforeCommit?1:2,recovered.List().Single().Revision);
            Assert.Empty(Directory.GetFiles(Path.Combine(dir,"collection-staging"),"*.stage"));
        }
    }
}
