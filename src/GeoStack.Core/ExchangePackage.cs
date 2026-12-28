// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoStack.Core;

public sealed class ExchangeException(string code, string location = "package") : IOException(code + ": " + location)
{ public string Code { get; } = code; }
public sealed record CollectionProgress(string Phase, long Completed, long Total);
public sealed record ExchangeCollection(string CollectionId, string SnapshotId, long Revision, string DisplayName,
    string ContentId, string ManifestJson, string? EntitiesJson, IReadOnlyList<MediaItem> Items);

public static class ExchangePackage
{
    public const long ArchiveLimit = 64L*1024*1024, TotalLimit=128L*1024*1024, MemberLimit=32L*1024*1024;
    public const long SafeInteger = 9007199254740991;
    private static readonly UTF8Encoding Utf8 = new(false,true);
    private static void Need(bool condition,string code,string at="package") { if(!condition)throw new ExchangeException(code,at); }
    private static bool Match(string value,string pattern)=>Regex.IsMatch(value,pattern,RegexOptions.CultureInvariant);
    private static string Text(JsonElement e)=>e.GetString()!;
    private static string S(JsonElement e,string key)=>Text(e.GetProperty(key));
    private static JsonElement P(JsonElement e,string key)=>e.GetProperty(key);
    private static bool Null(JsonElement e)=>e.ValueKind==JsonValueKind.Null;
    private static void Fields(JsonElement e,params string[] fields)
    { Need(e.ValueKind==JsonValueKind.Object,"E_SCHEMA");var names=e.EnumerateObject().Select(p=>p.Name).ToArray();Need(names.Length==fields.Length && names.ToHashSet(StringComparer.Ordinal).SetEquals(fields),"E_SCHEMA"); }
    private static void String(JsonElement e,int max=1024)=>Need(e.ValueKind==JsonValueKind.String && Text(e).EnumerateRunes().Count() is var n && n>0 && n<=max,"E_SCHEMA");
    private static void Choice(JsonElement e,params string[] values) { String(e);Need(values.Contains(Text(e),StringComparer.Ordinal),"E_SCHEMA"); }
    private static long Integer(JsonElement e,long min=0,long max=SafeInteger)
    { Need(e.ValueKind==JsonValueKind.Number && Match(e.GetRawText(),"^-?[0-9]+$") && e.TryGetInt64(out _),"E_SCHEMA");var n=e.GetInt64();Need(n>=min&&n<=max,"E_SCHEMA");return n; }
    private static void Id(JsonElement e){String(e,64);Need(Match(Text(e),"^[A-Za-z0-9_-]+$"),"E_SCHEMA");}
    private static void Uuid(JsonElement e){String(e,36);Need(Match(Text(e),"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$"),"E_SCHEMA");}
    private static void Digest(JsonElement e){String(e,64);Need(Match(Text(e),"^[0-9a-f]{64}$"),"E_SCHEMA");}
    private static void Timestamp(JsonElement e){String(e);Need(DateTime.TryParseExact(Text(e),"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,DateTimeStyles.None,out _),"E_METADATA");}
    private static void Array(JsonElement e,int max=10000){Need(e.ValueKind==JsonValueKind.Array,"E_SCHEMA");Need(e.GetArrayLength()<=max,"E_LIMIT");}
    private static JsonDocument Json(byte[] bytes)
    {
        try
        {
            Need(!bytes.AsSpan().StartsWith(new byte[]{239,187,191}),"E_JSON");
            var doc=JsonDocument.Parse(Utf8.GetString(bytes),new JsonDocumentOptions{MaxDepth=33});
            Walk(doc.RootElement,0);return doc;
        }
        catch(ExchangeException){throw;}catch(JsonException ex){throw new ExchangeException(ex.Message.Contains("depth",StringComparison.OrdinalIgnoreCase)?"E_LIMIT":"E_JSON");}catch(Exception ex)when(ex is InvalidOperationException or DecoderFallbackException){throw new ExchangeException("E_JSON");}
    }
    private static void Walk(JsonElement e,int depth)
    {
        Need(depth<=32,"E_LIMIT");
        if(e.ValueKind==JsonValueKind.Object){var seen=new HashSet<string>(StringComparer.Ordinal);foreach(var p in e.EnumerateObject()){Need(seen.Add(p.Name),"E_JSON");CheckString(p.Name);Walk(p.Value,depth+1);}}
        if(e.ValueKind==JsonValueKind.Array)foreach(var v in e.EnumerateArray())Walk(v,depth+1);
        if(e.ValueKind==JsonValueKind.String)CheckString(Text(e));
        if(e.ValueKind==JsonValueKind.Number)Need(e.TryGetDouble(out var d)&&double.IsFinite(d),"E_JSON");
    }
    private static void CheckString(string value)
    { Need(value.EnumerateRunes().Count()<=4096,"E_LIMIT");Need(!value.Any(c=>c<32),"E_JSON");for(var i=0;i<value.Length;i++)if(char.IsSurrogate(value[i])){Need(char.IsHighSurrogate(value[i])&&i+1<value.Length&&char.IsLowSurrogate(value[i+1]),"E_JSON");i++;} }
    private static void Capture(JsonElement e)
    {
        Fields(e,"value","precision","utc_offset_minutes","source","confidence");
        Choice(P(e,"precision"),"date","second","unknown");Choice(P(e,"source"),"exif","filename","mtime","manual","unknown");Choice(P(e,"confidence"),"high","medium","low","unknown");
        if(!Null(P(e,"utc_offset_minutes")))Integer(P(e,"utc_offset_minutes"),-840,840);
        if(Null(P(e,"value"))){Need(S(e,"precision")=="unknown"&&Null(P(e,"utc_offset_minutes"))&&S(e,"source")=="unknown"&&S(e,"confidence")=="unknown","E_METADATA");return;}
        String(P(e,"value"));var precision=S(e,"precision");Need(precision!="unknown"&&S(e,"source")!="unknown","E_METADATA");
        Need(DateTime.TryParseExact(S(e,"value"),precision=="date"?"yyyy-MM-dd":"yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out _),"E_METADATA");
        Need(precision!="date"||Null(P(e,"utc_offset_minutes")),"E_METADATA");
    }
    private static void Point(JsonElement e)
    {Fields(e,"latitude","longitude");foreach(var (key,min,max) in new[]{("latitude",-90,90),("longitude",-180,180)}){var n=P(e,key);Need(n.ValueKind==JsonValueKind.Number&&n.TryGetDouble(out var d)&&double.IsFinite(d)&&d>=min&&d<=max,"E_SCHEMA");}}
    private static void Provenance(JsonElement e){Fields(e,"index_generation","row_id");Uuid(P(e,"index_generation"));String(P(e,"row_id"));}
    private static void Place(JsonElement e){Fields(e,"country_code","region","city","geonames_id");if(!Null(P(e,"country_code"))){String(P(e,"country_code"),2);Need(Match(S(e,"country_code"),"^[A-Z]{2}$"),"E_SCHEMA");}foreach(var k in new[]{"region","city"})if(!Null(P(e,k)))String(P(e,k));if(!Null(P(e,"geonames_id")))Integer(P(e,"geonames_id"));}
    public static Task<ExchangeCollection> ReadAsync(string path,IProgress<CollectionProgress>? progress=null,CancellationToken cancellationToken=default)
        =>Task.Run(()=>Read(path,progress,cancellationToken),cancellationToken);
    public static ExchangeCollection Read(string path,IProgress<CollectionProgress>? progress=null,CancellationToken token=default)
    {
        try{return ReadCore(path,progress,token);}
        catch(ExchangeException){throw;}
        catch(Exception ex)when(ex is KeyNotFoundException or InvalidOperationException or FormatException or OverflowException){throw new ExchangeException("E_SCHEMA");}
        catch(DecoderFallbackException){throw new ExchangeException("E_JSON");}
    }
    private static ExchangeCollection ReadCore(string path,IProgress<CollectionProgress>? progress,CancellationToken token)
    {
        Need(new FileInfo(path).Length<=ArchiveLimit,"E_LIMIT");var checksums=ExchangeZip.Validate(path);var members=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        try
        {
            using var archive=ZipFile.OpenRead(path);Need(archive.Entries.Count<=10003,"E_LIMIT");var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
            foreach(var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();var name=entry.FullName;
                Need(name.Length<=128&&Match(name,"^[A-Za-z0-9_.-]+(/[A-Za-z0-9_.-]+)*$")&&name.Split('/').All(p=>p!="."&&p!=".."),"E_ARCHIVE_PATH",name);
                Need(names.Add(name),"E_ARCHIVE_DUPLICATE",name);var mode=(entry.ExternalAttributes>>16)&0xffff;
                Need((mode&0xf000) is 0 or 0x8000 && (mode&0x49)==0,"E_ZIP");
                long limit=name=="manifest.json"?1048576:name=="entities.json"?8388608:MemberLimit;
                Need(entry.Length<=limit&&entry.Length<=Math.Max(1,entry.CompressedLength)*200,"E_LIMIT",name);total+=entry.Length;Need(total<=TotalLimit,"E_LIMIT");
                using var input=entry.Open();using var output=new MemoryStream();var buffer=new byte[65536];int n;while((n=input.Read(buffer))>0){token.ThrowIfCancellationRequested();Need(output.Length+n<=limit,"E_LIMIT");output.Write(buffer,0,n);}Need(output.Length==entry.Length,"E_INTEGRITY");var payload=output.ToArray();Need(ExchangeZip.Crc32(payload)==checksums[name],"E_ZIP");members.Add(name,payload);
                progress?.Report(new("Validating",members.Count,archive.Entries.Count));
            }
        }
        catch(ExchangeException){throw;}catch(OperationCanceledException){throw;}catch(Exception ex)when(ex is InvalidDataException or NotSupportedException){throw new ExchangeException("E_ZIP");}
        Need(members.ContainsKey("manifest.json")&&members.ContainsKey("media.jsonl"),"E_INVENTORY");
        using var manifest=Json(members["manifest.json"]);var m=manifest.RootElement;
        Need(m.ValueKind==JsonValueKind.Object&&m.TryGetProperty("version",out var version)&&version.ValueKind==JsonValueKind.Object&&version.TryGetProperty("major",out var major)&&major.ValueKind==JsonValueKind.Number&&major.TryGetInt32(out var v)&&v==1,"E_VERSION");
        Fields(m,"format","version","collection_id","snapshot_id","revision","display_name","producer","created_at","profile","required_capabilities","optional_capabilities","record_count","inventory","extensions");
        Choice(P(m,"format"),"sorta-geostack-exchange");Fields(P(m,"version"),"major","minor");Integer(P(P(m,"version"),"major"),1,1);Integer(P(P(m,"version"),"minor"));Uuid(P(m,"collection_id"));Uuid(P(m,"snapshot_id"));var revision=Integer(P(m,"revision"),1);String(P(m,"display_name"));Fields(P(m,"producer"),"name","version");String(P(P(m,"producer"),"name"));String(P(P(m,"producer"),"version"));Timestamp(P(m,"created_at"));Choice(P(m,"profile"),"references","previews");Need(P(m,"extensions").ValueKind==JsonValueKind.Object,"E_SCHEMA");
        var required=Caps(P(m,"required_capabilities"));var optional=Caps(P(m,"optional_capabilities"));Need(!required.Overlaps(optional),"E_CAPABILITY");Need(required.Count==0&&S(m,"profile")=="references","E_CAPABILITY");
        var count=Integer(P(m,"record_count"),1,10000);Array(P(m,"inventory"),10002);var inventory=new HashSet<string>(StringComparer.Ordinal);string? previous=null;
        foreach(var i in P(m,"inventory").EnumerateArray())
        {Fields(i,"path","bytes","sha256");String(P(i,"path"),128);var name=S(i,"path");var length=Integer(P(i,"bytes"));Digest(P(i,"sha256"));Need(length<=MemberLimit,"E_LIMIT");Need(inventory.Add(name)&&(previous==null||string.CompareOrdinal(previous,name)<0)&&name is "media.jsonl" or "entities.json","E_INVENTORY");previous=name;Need(members.TryGetValue(name,out var data)&&data.LongLength==length&&Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()==S(i,"sha256"),"E_INTEGRITY",name);}
        Need(inventory.SetEquals(members.Keys.Where(n=>n!="manifest.json")),"E_INVENTORY");
        var media=members["media.jsonl"];Need(media.Length>0&&media[^1]==10&&!media.Contains((byte)13),"E_JSON");var lines=Utf8.GetString(media).Split('\n');Need(lines.Length-1==count,"E_COUNT");var records=new List<MediaItem>();var ids=new HashSet<string>(StringComparer.Ordinal);var usedPeople=new HashSet<string>(StringComparer.Ordinal);var usedEvents=new HashSet<string>(StringComparer.Ordinal);
        foreach(var line in lines[..^1]){token.ThrowIfCancellationRequested();Need(Utf8.GetByteCount(line)<=65536,"E_LIMIT");using var doc=Json(Utf8.GetBytes(line));records.Add(Record(doc.RootElement,m,ids,usedPeople,usedEvents));}
        var entities=members.GetValueOrDefault("entities.json");Entities(entities,usedPeople,usedEvents);
        return new(S(m,"collection_id"),S(m,"snapshot_id"),revision,S(m,"display_name"),Convert.ToHexString(SHA256.HashData(members["manifest.json"])).ToLowerInvariant(),Utf8.GetString(members["manifest.json"]),entities==null?null:Utf8.GetString(entities),records);
    }
    private static HashSet<string> Caps(JsonElement e){Array(e,32);var values=new HashSet<string>(StringComparer.Ordinal);foreach(var v in e.EnumerateArray()){Id(v);Need(values.Add(Text(v)),"E_CAPABILITY");}return values;}
    private static MediaItem Record(JsonElement e,JsonElement manifest,HashSet<string> ids,HashSet<string> usedPeople,HashSet<string> usedEvents)
    {
        Fields(e,"record_id","kind","display_name","producer_ref","original","capture","original_gps","inferred_places","manual_place","layout_decision","derived","people","events","classifications","preview","extensions");
        Id(P(e,"record_id"));Need(ids.Add(S(e,"record_id")),"E_IDENTITY");Choice(P(e,"kind"),"photo","raw","video");String(P(e,"display_name"));if(!Null(P(e,"producer_ref")))Provenance(P(e,"producer_ref"));Capture(P(e,"capture"));Need(P(e,"extensions").ValueKind==JsonValueKind.Object,"E_SCHEMA");
        var o=P(e,"original");Fields(o,"locator","availability","indexed_bytes","native_digest","content");Choice(P(o,"availability"),"available","unavailable","unknown");if(!Null(P(o,"indexed_bytes")))Integer(P(o,"indexed_bytes"));
        var native=P(o,"native_digest");if(!Null(native)){Fields(native,"algorithm","value","evidence");Choice(P(native,"algorithm"),"sha256","blake3");Digest(P(native,"value"));Choice(P(native,"evidence"),"indexed");}
        var content=P(o,"content");string? digest=null;long? bytes=null;
        if(!Null(content)){Fields(content,"sha256","bytes","evidence","verified_at");Digest(P(content,"sha256"));bytes=Integer(P(content,"bytes"));Choice(P(content,"evidence"),"fresh","cached");Timestamp(P(content,"verified_at"));Need(S(content,"evidence")!="fresh"||S(o,"availability")=="available","E_METADATA");digest=S(content,"sha256");}
        OriginalLocator? locator=null;var l=P(o,"locator");if(!Null(l))
        {
            Fields(l,"type","value");Choice(P(l,"type"),"windows_path","android_content_uri");String(P(l,"value"),4096);var value=S(l,"value");
            if(S(l,"type")=="windows_path")
            {
                Need(Match(value,@"^[A-Za-z]:\\(?:[^<>:""/|?*\x00-\x1f\\]+\\)*[^<>:""/|?*\x00-\x1f\\]+$"),"E_LOCATOR");
                var reserved=new HashSet<string>(new[]{"CON","PRN","AUX","NUL"}.Concat(Enumerable.Range(1,9).SelectMany(n=>new[]{"COM"+n,"LPT"+n})),StringComparer.OrdinalIgnoreCase);
                Need(value[3..].Split('\\').All(c=>c is not "." and not ".."&&!c.EndsWith('.')&&!c.EndsWith(' ')&&!reserved.Contains(c.Split('.')[0])),"E_LOCATOR");
            }
            else Need(Match(value,@"^content://[^\s]+$"),"E_LOCATOR");locator=new(S(l,"type"),value);
        }
        Need(S(o,"availability")!="available"||locator!=null,"E_LOCATOR");
        double? latitude=null,longitude=null;var gps=P(e,"original_gps");if(!Null(gps)){Fields(gps,"point","evidence");Point(P(gps,"point"));Choice(P(gps,"evidence"),"current_file_metadata");latitude=P(P(gps,"point"),"latitude").GetDouble();longitude=P(P(gps,"point"),"longitude").GetDouble();}
        Array(P(e,"inferred_places"),32);foreach(var place in P(e,"inferred_places").EnumerateArray()){Fields(place,"place","method","confidence");Place(P(place,"place"));Choice(P(place,"method"),"session","trip","path","visual");Choice(P(place,"confidence"),"high","medium","low","unknown");}
        var manual=P(e,"manual_place");if(!Null(manual)){Fields(manual,"place","assigned_at");Place(P(manual,"place"));if(!Null(P(manual,"assigned_at")))Timestamp(P(manual,"assigned_at"));}
        var layout=P(e,"layout_decision");if(!Null(layout)){Fields(layout,"action","target");Choice(P(layout,"action"),"exclude","reassign");if(!Null(P(layout,"target")))String(P(layout,"target"));Need((S(layout,"action")=="exclude")==Null(P(layout,"target")),"E_METADATA");}
        var derived=P(e,"derived");if(!Null(derived))
        {
            Fields(derived,"source","operation","inherited_fields","inherited_gps");Provenance(P(derived,"source"));String(P(derived,"operation"));Array(P(derived,"inherited_fields"),5);var fields=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in P(derived,"inherited_fields").EnumerateArray()){Fields(item,"field","source");Choice(P(item,"field"),"capture","gps","people","events","classification");Provenance(P(item,"source"));Need(fields.Add(S(item,"field")),"E_PROVENANCE");}
            if(!Null(P(derived,"inherited_gps"))){Point(P(derived,"inherited_gps"));Need(fields.Contains("gps"),"E_PROVENANCE");}Need(!fields.Contains("gps")||Null(gps),"E_PROVENANCE");
        }
        foreach(var (key,used) in new[]{("people",usedPeople),("events",usedEvents)}){Array(P(e,key),256);var refs=new HashSet<string>(StringComparer.Ordinal);foreach(var id in P(e,key).EnumerateArray()){Id(id);Need(refs.Add(Text(id)),"E_REFERENCE");used.Add(Text(id));}}
        Array(P(e,"classifications"),64);foreach(var c in P(e,"classifications").EnumerateArray()){Fields(c,"label","source","confidence");String(P(c,"label"));Choice(P(c,"source"),"manual","model","heuristic");var confidence=P(c,"confidence");if(!Null(confidence))Need(confidence.ValueKind==JsonValueKind.Number&&confidence.TryGetDouble(out var d)&&d>=0&&d<=1,"E_SCHEMA");}
        Need(Null(P(e,"preview")),"E_CAPABILITY");
        var binding=new ImportedMediaBinding(S(manifest,"collection_id"),S(manifest,"snapshot_id"),S(e,"record_id"),S(e,"display_name"),locator,digest,bytes,e.GetRawText());
        var captured=P(P(e,"capture"),"value");return new(locator?.Type=="windows_path"?locator.Value:"",latitude,longitude,S(e,"kind")=="video"?"Video":"Photo",Null(captured)?null:Text(captured)){Imported=binding};
    }
    private static void Entities(byte[]? data,HashSet<string> usedPeople,HashSet<string> usedEvents)
    {
        using var doc=data==null?null:Json(data);var knownPeople=new HashSet<string>(StringComparer.Ordinal);var knownEvents=new HashSet<string>(StringComparer.Ordinal);
        if(doc!=null)
        {
            var e=doc.RootElement;Fields(e,"people","events");Array(P(e,"people"),20000);Array(P(e,"events"),20000);Need(P(e,"people").GetArrayLength()+P(e,"events").GetArrayLength()<=20000,"E_LIMIT");
            foreach(var person in P(e,"people").EnumerateArray()){Fields(person,"person_id","name");Id(P(person,"person_id"));String(P(person,"name"));Need(knownPeople.Add(S(person,"person_id")),"E_IDENTITY");}
            foreach(var ev in P(e,"events").EnumerateArray()){Fields(ev,"event_id","name","origin","name_is_manual","started","ended");Id(P(ev,"event_id"));String(P(ev,"name"));Choice(P(ev,"origin"),"auto","manual");Need(P(ev,"name_is_manual").ValueKind is JsonValueKind.True or JsonValueKind.False,"E_SCHEMA");Capture(P(ev,"started"));Capture(P(ev,"ended"));Need(knownEvents.Add(S(ev,"event_id")),"E_IDENTITY");}
        }
        Need(knownPeople.SetEquals(usedPeople)&&knownEvents.SetEquals(usedEvents),"E_REFERENCE");
    }
}
