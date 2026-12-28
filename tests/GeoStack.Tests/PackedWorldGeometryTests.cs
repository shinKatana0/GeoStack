// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GeoStack.App;
using Xunit;
namespace GeoStack.Tests;

public sealed class PackedWorldGeometryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackedPathsPreserveExactCoordinatesFiguresAndHoles(bool polygon)
    {
        var paths=new Point[][] {
            [new(.123456789,.2),new(.8,.2),new(.8,.9),new(.123456789,.2)],
            [new(.3,.4),new(.5,.4),new(.5,.6),new(.3,.4)]};
        var expected=new StreamGeometry{FillRule=FillRule.EvenOdd};
        using(var context=expected.Open())foreach(var path in paths)
        {context.BeginFigure(path[0],polygon,polygon);context.PolyLineTo(path[1..],true,false);}
        expected.Freeze();
        var packed=paths.SelectMany(path=>new[]{(uint)path.Length}.Concat(path.SelectMany(p=>new[]{(uint)Math.Round(p.X*1e9),(uint)Math.Round(p.Y*1e9)}))).ToArray();
        var store=new NativeAtlasPilot.WorldGeometryStore();
        var shape=new NativeAtlasPilot.Shape(12,"land",polygon,packed,expected.Bounds,store);
        store.BeginFrame();var actual=store.Get(shape);store.EndFrame();
        Assert.True(actual.IsFrozen);Assert.Equal(expected.Bounds,actual.Bounds);
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture),actual.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(expected.FillContains(new Point(.4,.45)),actual.FillContains(new Point(.4,.45)));
    }

    [Fact]
    public void SceneRetainsVisibleGeometryAndReleasesGeometryAfterItLeavesTheView()
    {
        var store=new NativeAtlasPilot.WorldGeometryStore();
        NativeAtlasPilot.Shape Shape()=>new(0,"land",true,[3,0,0,1000000000,0,0,1000000000],new Rect(0,0,1,1),store);
        var first=Shape();var second=Shape();
        store.BeginFrame();var geometry=store.Get(first);store.EndFrame();Assert.Equal(1,store.Count);
        store.BeginFrame();Assert.Same(geometry,store.Get(first));store.Get(second);store.EndFrame();Assert.Equal(2,store.Count);
        // A retained drawing keeps its frozen geometry even after the atlas releases its reference.
        var drawing=new GeometryDrawing(Brushes.Black,null,geometry);drawing.Freeze();
        store.BeginFrame();store.Get(second);store.EndFrame();Assert.Equal(1,store.Count);
        Assert.Same(geometry,drawing.Geometry);Assert.True(drawing.Geometry.FillContains(new Point(.2,.2)));
        store.BeginFrame();Assert.NotSame(geometry,store.Get(first));store.EndFrame();Assert.Equal(1,store.Count);
        store.BeginFrame();store.EndFrame();Assert.Equal(0,store.Count);
    }
}
