// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
namespace GeoStack.Core;

/// <summary>Coalesce overlapping missing coverage without exceeding the existing per-package budget.</summary>
public static class MapCoverageCoalescer
{
    public static IReadOnlyList<MapDownloadArea> Merge(IEnumerable<MapDownloadArea> input,CancellationToken token)
    {
        var result=input.ToList();
        for(var i=0;i<result.Count;i++)for(var j=i+1;j<result.Count;j++)
        {
            token.ThrowIfCancellationRequested();var a=result[i];var b=result[j];
            if(a.Installed || b.Installed || !a.Supported || !b.Supported || a.IsContext!=b.IsContext)continue;
            var set=a.Tiles.ToHashSet();var overlap=b.Tiles.Count(set.Contains);
            if(overlap<Math.Min(a.Tiles.Count,b.Tiles.Count)*.25)continue;
            // Longitude ranges are unwrapped around the first area's center, including the dateline.
            var left=(a.West+180)/360;var right=left+((a.East-a.West+360)%360)/360;
            var middle=(left+right)/2;var other=(b.West+180)/360;
            other=middle+Geo.WrappedDelta(other-middle);var otherRight=other+((b.East-b.West+360)%360)/360;
            var west=Geo.WrapLongitude(Math.Min(left,other)*360-180);var east=Geo.WrapLongitude(Math.Max(right,otherRight)*360-180);
            var south=Math.Min(a.South,b.South);var north=Math.Max(a.North,b.North);
            var tiles=new List<DownloadTile>();
            for(var z=a.IsContext?8:10;z<=(a.IsContext?10:15);z++)
            {
                var n=1<<z;var x0=Math.Clamp((int)Math.Floor((west+180)/360*n),0,n-1);var x1=Math.Clamp((int)Math.Floor((east+180)/360*n),0,n-1);
                var y0=Math.Clamp((int)Math.Floor(Geo.Project(north,0).Y*n),0,n-1);var y1=Math.Clamp((int)Math.Floor(Geo.Project(south,0).Y*n),0,n-1);
                var xs=west<=east?Enumerable.Range(x0,x1-x0+1):Enumerable.Range(x0,n-x0).Concat(Enumerable.Range(0,x1+1));
                foreach(var x in xs)for(var y=y0;y<=y1;y++){tiles.Add(new(z,x,y));if(tiles.Count>LibraryMapPlanner.TileLimit)break;}
                if(tiles.Count>LibraryMapPlanner.TileLimit)break;
            }
            if(tiles.Count>LibraryMapPlanner.TileLimit)continue;
            var names=a.Places.Concat(a.Place==null?[]:new[]{a.Place}).Concat(b.Places).Concat(b.Place==null?[]:new[]{b.Place}).Distinct().ToArray();
            var identity=FormattableString.Invariant($"{west:F7},{south:F7},{east:F7},{north:F7}:{a.IsContext}");
            var id=(a.IsContext?"region-":"library-")+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity)))[..16].ToLowerInvariant();
            result[i]=a with{Id=id,West=west,South=south,East=east,North=north,Tiles=tiles,MediaCount=a.MediaCount+b.MediaCount,MissingCount=a.MissingCount+b.MissingCount,Isolated=a.Isolated&&b.Isolated,Places=names};
            result.RemoveAt(j);i=Math.Max(-1,i-1);break;
        }
        return result;
    }
}
