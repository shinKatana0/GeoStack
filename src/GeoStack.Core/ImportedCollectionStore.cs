// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;

namespace GeoStack.Core;

public enum CollectionImportDecision { AcceptNew, AcceptReplace, Noop, RejectOlder, RejectRevisionConflict, RejectSnapshotConflict }
public sealed record CollectionHead(string CollectionId,string SnapshotId,long Revision,string DisplayName,string ContentId,int Count);
public sealed record CollectionImportResult(CollectionImportDecision Decision,CollectionHead Head,bool Committed,bool CleanupPending=false);
public enum CollectionImportBoundary { Staged, BeforeActivation, BeforeCommit, AfterCommit, BeforeCleanup }

public sealed class ImportedCollectionStore
{
    private readonly string dbPath,staging;
    private static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=false};
    public Action<CollectionImportBoundary>? Boundary { get; set; }
    public ImportedCollectionStore(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);dbPath=Path.Combine(dataDirectory,"collections.db");staging=Path.Combine(dataDirectory,"collection-staging");Directory.CreateDirectory(staging);
        using(var initialization=InitializationLock(Path.Combine(dataDirectory,"collection-init.lock")))
        using(var db=Open())db.Execute("PRAGMA journal_mode=WAL; CREATE TABLE IF NOT EXISTS heads(id TEXT PRIMARY KEY,payload TEXT NOT NULL); CREATE TABLE IF NOT EXISTS snapshots(id TEXT PRIMARY KEY,collection_id TEXT NOT NULL,revision INTEGER NOT NULL,content_id TEXT NOT NULL); CREATE TABLE IF NOT EXISTS records(collection_id TEXT NOT NULL,position INTEGER NOT NULL,payload TEXT NOT NULL,PRIMARY KEY(collection_id,position)); CREATE TABLE IF NOT EXISTS metadata(collection_id TEXT PRIMARY KEY,manifest TEXT NOT NULL,entities TEXT);");
        // A live operation holds its stage open denying delete/write. Only orphan stages are reclaimed.
        foreach(var file in Directory.EnumerateFiles(staging,"*.stage").Where(p=>Guid.TryParseExact(Path.GetFileNameWithoutExtension(p),"N",out _)))try{using(var guard=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){using(var owned=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}File.Delete(file);}File.Delete(file+".lock");}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private static FileStream InitializationLock(string path)
    {
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        while(true)try{return new(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException)when(deadline.Elapsed<TimeSpan.FromSeconds(10)){Thread.Sleep(20);}
    }
    private CollectionSqlite Open()
    {
        var db=new CollectionSqlite(dbPath);try{db.Execute("PRAGMA busy_timeout=10000; PRAGMA synchronous=FULL;");return db;}catch{db.Dispose();throw;}
    }
    public IReadOnlyList<CollectionHead> List(){using var db=Open();return db.Query("SELECT payload FROM heads ORDER BY id").Select(row=>JsonSerializer.Deserialize<CollectionHead>(row[0]!,Json)!).ToArray();}
    public ExchangeCollection? Read(string collectionId)
    {
        using var db=Open();db.Execute("BEGIN;");try
        {
            var rows=db.Query("SELECT payload FROM heads WHERE id="+CollectionSqlite.Quote(collectionId));if(rows.Count==0){db.Execute("COMMIT;");return null;}var h=JsonSerializer.Deserialize<CollectionHead>(rows[0][0]!,Json)!;
            var metadata=db.Query("SELECT manifest,entities FROM metadata WHERE collection_id="+CollectionSqlite.Quote(collectionId)).Single();
            var records=db.Query("SELECT payload FROM records WHERE collection_id="+CollectionSqlite.Quote(collectionId)+" ORDER BY position").Select(r=>JsonSerializer.Deserialize<MediaItem>(r[0]!,Json)!).ToArray();db.Execute("COMMIT;");return new(h.CollectionId,h.SnapshotId,h.Revision,h.DisplayName,h.ContentId,metadata[0]!,metadata[1],records);
        }catch{db.Execute("ROLLBACK;");throw;}
    }
    public async Task<CollectionImportResult> ImportAsync(string packagePath,IProgress<CollectionProgress>? progress=null,CancellationToken cancellationToken=default)
    {
        var owned=Path.Combine(staging,Guid.NewGuid().ToString("N")+".stage");CollectionImportResult? result=null;FileStream? ownership=null;
        try
        {
            ownership=new FileStream(owned+".lock",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
            await using(var stage=new FileStream(owned,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
            {
                await using var source=new FileStream(packagePath,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous);
                if(source.Length>ExchangePackage.ArchiveLimit)throw new ExchangeException("E_LIMIT");
                var buffer=new byte[65536];int n;long copied=0;
                while((n=await source.ReadAsync(buffer,cancellationToken))>0){copied+=n;if(copied>ExchangePackage.ArchiveLimit)throw new ExchangeException("E_LIMIT");await stage.WriteAsync(buffer.AsMemory(0,n),cancellationToken);progress?.Report(new("Staging",copied,source.Length));}
                await stage.FlushAsync(cancellationToken);stage.Flush(true);
            }
            using(var lease=new FileStream(owned,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                Boundary?.Invoke(CollectionImportBoundary.Staged);
                var package=await ExchangePackage.ReadAsync(owned,progress,cancellationToken);cancellationToken.ThrowIfCancellationRequested();Boundary?.Invoke(CollectionImportBoundary.BeforeActivation);
                result=await Task.Run(()=>Activate(package,cancellationToken),CancellationToken.None);
            }
            ownership.Dispose();ownership=null;
            try{Boundary?.Invoke(CollectionImportBoundary.BeforeCleanup);File.Delete(owned);return result;}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return result with{CleanupPending=true};}
        }
        finally
        {
            ownership?.Dispose();
            if(result==null||!result.Committed)try{File.Delete(owned);}catch(IOException){}catch(UnauthorizedAccessException){}
            try{File.Delete(owned+".lock");}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    private CollectionImportResult Activate(ExchangeCollection package,CancellationToken token=default)
    {
        var head=new CollectionHead(package.CollectionId,package.SnapshotId,package.Revision,package.DisplayName,package.ContentId,package.Items.Count);using var db=Open();db.Execute("BEGIN IMMEDIATE;");var committed=false;CollectionImportDecision decision;
        try
        {
            token.ThrowIfCancellationRequested();var seen=db.Query("SELECT collection_id,revision,content_id FROM snapshots WHERE id="+CollectionSqlite.Quote(head.SnapshotId));
            if(seen.Count>0&&(seen[0][0]!=head.CollectionId||seen[0][1]!=head.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)||seen[0][2]!=head.ContentId))decision=CollectionImportDecision.RejectSnapshotConflict;
            else
            {
                var current=db.Query("SELECT payload FROM heads WHERE id="+CollectionSqlite.Quote(head.CollectionId));var old=current.Count==0?null:JsonSerializer.Deserialize<CollectionHead>(current[0][0]!,Json);
                decision=old==null?CollectionImportDecision.AcceptNew:head.Revision<old.Revision?CollectionImportDecision.RejectOlder:head.SnapshotId==old.SnapshotId?CollectionImportDecision.Noop:head.Revision==old.Revision?CollectionImportDecision.RejectRevisionConflict:CollectionImportDecision.AcceptReplace;
            }
            if(decision is not CollectionImportDecision.AcceptNew and not CollectionImportDecision.AcceptReplace){db.Execute("ROLLBACK;");return new(decision,head,false);}
            db.Execute("INSERT OR IGNORE INTO snapshots VALUES("+CollectionSqlite.Quote(head.SnapshotId)+","+CollectionSqlite.Quote(head.CollectionId)+","+head.Revision+","+CollectionSqlite.Quote(head.ContentId)+"); DELETE FROM records WHERE collection_id="+CollectionSqlite.Quote(head.CollectionId)+";");
            for(var i=0;i<package.Items.Count;i++)db.Execute("INSERT INTO records VALUES("+CollectionSqlite.Quote(head.CollectionId)+","+i+","+CollectionSqlite.Quote(JsonSerializer.Serialize(package.Items[i],Json))+");");
            db.Execute("INSERT OR REPLACE INTO heads VALUES("+CollectionSqlite.Quote(head.CollectionId)+","+CollectionSqlite.Quote(JsonSerializer.Serialize(head,Json))+"); INSERT OR REPLACE INTO metadata VALUES("+CollectionSqlite.Quote(head.CollectionId)+","+CollectionSqlite.Quote(package.ManifestJson)+","+(package.EntitiesJson==null?"NULL":CollectionSqlite.Quote(package.EntitiesJson))+");");
            Boundary?.Invoke(CollectionImportBoundary.BeforeCommit);token.ThrowIfCancellationRequested();db.Execute("COMMIT;");committed=true;
        }
        catch{if(!committed)db.Execute("ROLLBACK;");throw;}
        try{Boundary?.Invoke(CollectionImportBoundary.AfterCommit);return new(decision,head,true);}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return new(decision,head,true,true);}
    }
    public void Remove(string collectionId)
    {
        using var db=Open();db.Execute("BEGIN IMMEDIATE;");try{var id=CollectionSqlite.Quote(collectionId);db.Execute("DELETE FROM records WHERE collection_id="+id+"; DELETE FROM metadata WHERE collection_id="+id+"; DELETE FROM heads WHERE id="+id+"; COMMIT;");}catch{db.Execute("ROLLBACK;");throw;}
    }
}

internal sealed class CollectionSqlite : IDisposable
{
    private IntPtr db;
    public static string Quote(string value)=>"'"+value.Replace("'","''")+"'";
    public CollectionSqlite(string path){if(sqlite3_open(path,out db)!=0)throw new IOException("Collection database could not open");}
    public void Execute(string sql){var rc=sqlite3_exec(db,sql,null,IntPtr.Zero,out var error);if(error!=IntPtr.Zero)sqlite3_free(error);if(rc!=0)throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));}
    public List<string?[]> Query(string sql)
    {
        var rows=new List<string?[]>();Callback cb=(_,n,values,_)=>{var row=new string?[n];for(var i=0;i<n;i++)row[i]=Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(values,i*IntPtr.Size));rows.Add(row);return 0;};var rc=sqlite3_exec(db,sql,cb,IntPtr.Zero,out var error);if(error!=IntPtr.Zero)sqlite3_free(error);GC.KeepAlive(cb);if(rc!=0)throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));return rows;
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]private delegate int Callback(IntPtr state,int count,IntPtr values,IntPtr names);
    [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)]private static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out IntPtr db);
    [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)]private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)]private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)]private static extern int sqlite3_exec(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,Callback? callback,IntPtr state,out IntPtr error);
    [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)]private static extern void sqlite3_free(IntPtr p);
}
