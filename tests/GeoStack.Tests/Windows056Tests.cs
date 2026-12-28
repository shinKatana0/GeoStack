// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using GeoStack.App;
using GeoStack.Core;
using Xunit;
namespace GeoStack.Tests;
public sealed class Windows056Tests
{
    [Fact] public void OverlappingCityRequestsKeepEveryDetailTileAndEveryPhoto()
    {
        var media=Enumerable.Range(0,500).Select(i=>new MediaItem(Path.GetFullPath($"synthetic-spb-{i}.jpg"),59.94+(i%2)*.035,30.31+(i%2)*.08,"Photo")).ToArray();
        var detail=LibraryMapPlanner.Build(media,[],(_,_)=>new(null,null,null,null),default);
        var plan=RegionalContextPlanner.Extend(detail,[],default);
        var tiles=plan.Areas.Where(a=>!a.IsContext).SelectMany(a=>a.Tiles).ToHashSet();
        Assert.All(detail.Areas.SelectMany(a=>a.Tiles),t=>Assert.Contains(t,tiles));
        Assert.Equal(media.Length,plan.Areas.Where(a=>!a.IsContext).Sum(a=>a.MediaCount));
        Assert.All(plan.Areas,a=>Assert.InRange(a.Tiles.Count,1,LibraryMapPlanner.TileLimit));
        Assert.Single(plan.Areas.Where(a=>a.IsContext));
    }
    [Fact] public void InstalledCoverageIsNeverExpandedIntoUnverifiedInstalledBounds()
    {
        var item=new MediaItem(Path.GetFullPath("synthetic.jpg"),47.38,8.54,"Photo");
        var area=LibraryMapPlanner.Build([item],[],(_,_)=>new(null,null,null,null),default).Areas.Single();
        var installed=area with{Installed=true,MissingCount=0};
        var merged=MapCoverageCoalescer.Merge([installed,area],default);
        Assert.Equal(2,merged.Count);Assert.Contains(installed,merged);
    }
    [Fact] public async Task FullSizePreviewsRespectDecodedByteBudgetAndRemainDecodableAfterEviction()
    {
        var root=Path.Combine(Environment.GetEnvironmentVariable("GEOSTACK_ROOT")!,".local","preview-budget-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var service=new PreviewService(Path.Combine(root,"profile"));var first="";
        for(var i=0;i<40;i++)
        {
            var path=Path.Combine(root,$"synthetic-{i}.jpg");File.Copy(Path.Combine(Environment.GetEnvironmentVariable("GEOSTACK_ROOT")!,".local/fixtures/Paris-01.jpg"),path);if(i==0)first=path;
            var image=await service.GetAsync(path);Assert.NotNull(image);Assert.True(image!.IsFrozen);Assert.InRange(service.MemoryBytes,1,PreviewService.MemoryByteBudget);
        }
        Assert.NotNull(await service.GetAsync(first));Assert.InRange(service.MemoryBytes,1,PreviewService.MemoryByteBudget);
    }
    [Theory]
    [InlineData(1200,1800)]
    [InlineData(1800,1200)]
    public async Task GeneratedAndDiskCachedPreviewsKeepTheSameBoundedDimensions(int width,int height)
    {
        var root=Path.Combine(Environment.GetEnvironmentVariable("GEOSTACK_ROOT")!,".local","preview-dimensions-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var path=Path.Combine(root,"synthetic.jpg");var pixels=new byte[width*height*3];Array.Fill(pixels,(byte)96);
        var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(width,height,96,96,System.Windows.Media.PixelFormats.Rgb24,null,pixels,width*3);bitmap.Freeze();
        var encoder=new System.Windows.Media.Imaging.JpegBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path))encoder.Save(stream);
        var hash=System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path));
        foreach(var thumbnail in new[]{true,false})
        {
            var first=Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(await new PreviewService(root).GetAsync(path,thumbnail));
            var second=Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(await new PreviewService(root).GetAsync(path,thumbnail));
            Assert.Equal((first.PixelWidth,first.PixelHeight),(second.PixelWidth,second.PixelHeight));
            Assert.InRange(Math.Max(second.PixelWidth,second.PixelHeight),1,thumbnail?256:1000);Assert.True(second.IsFrozen);
        }
        Assert.Equal(hash,System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
    }
}
