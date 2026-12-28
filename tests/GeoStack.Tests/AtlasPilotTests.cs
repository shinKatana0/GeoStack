// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using GeoStack.App;
using Xunit;

namespace GeoStack.Tests;

public sealed class AtlasPilotTests
{
    private static string Folder()
    {
        var root=Environment.GetEnvironmentVariable("GEOSTACK_ROOT")??Path.GetFullPath("../../../../../",AppContext.BaseDirectory);var folder=TestStorage.Create(root);Directory.CreateDirectory(folder);return folder;
    }
    private static void Write(string folder,string id,int schema,double[][][] paths)
    {
        var feature=new NativeAtlasPilot.Feature(0,"land",true,paths);var data=new NativeAtlasPilot.Package(schema,id,[-180,-85,180,85],[feature],[]);
        using var file=File.Create(Path.Combine(folder,id+".gsatlas"));using var gzip=new GZipStream(file,CompressionLevel.SmallestSize);JsonSerializer.Serialize(gzip,data);
    }
    [Fact] public async Task OptionalAtlasRejectsUnknownSchemaBeforeEnteringProductionRenderer()
    {
        var folder=Folder();Write(folder,"world",99,[]);await Assert.ThrowsAsync<InvalidDataException>(()=>NativeAtlasPilot.LoadAsync(folder,folder));
    }
    [Fact] public async Task OptionalAtlasRejectsOutOfRangeCoordinates()
    {
        var folder=Folder();Write(folder,"world",1,[[[2,.5],[.5,.5],[.5,.6],[2,.5]]]);await Assert.ThrowsAsync<InvalidDataException>(()=>NativeAtlasPilot.LoadAsync(folder,folder));
    }
    [Fact] public async Task PackedCoordinatesPreserveGeometryAndRejectExtraOrMissingOrdinates()
    {
        var folder=Folder();Write(folder,"world",1,[[[.123456789123,.5],[.5,.5],[.5,.6],[.123456789123,.5]]]);
        await using(var atlas=await NativeAtlasPilot.LoadAsync(folder,folder)){Assert.Equal(1,atlas.FeatureCount);Assert.Equal(4,atlas.VertexCount);}
        foreach(var coordinate in new[]{new[]{.5},new[]{.5,.5,.5}})
        {
            var invalid=Folder();Write(invalid,"world",1,[[coordinate,[.5,.6]]]);
            await Assert.ThrowsAsync<InvalidDataException>(()=>NativeAtlasPilot.LoadAsync(invalid,invalid));
        }
    }
}
