// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Windows;
using System.Windows.Media;
namespace GeoStack.App;

public sealed partial class NativeAtlasPilot
{
    // Coordinates remain in their exact on-disk quantization. Only the scene being drawn owns WPF geometry.
    // DrawingContext retains its own frozen resources until WPF replaces the previous scene.
    internal sealed class WorldGeometryStore
    {
        private readonly Dictionary<Shape,StreamGeometry> decoded=[];
        private readonly HashSet<Shape> used=[];
        internal int Count=>decoded.Count;
        internal void BeginFrame()=>used.Clear();
        internal void EndFrame()
        {
            foreach(var shape in decoded.Keys.Where(s=>!used.Contains(s)).ToArray())decoded.Remove(shape);
        }
        internal Geometry Get(Shape shape)
        {
            used.Add(shape);
            if(decoded.TryGetValue(shape,out var geometry))return geometry;
            geometry=new StreamGeometry{FillRule=FillRule.EvenOdd};
            var coordinates=shape.Coordinates;var offset=0;
            using(var context=geometry.Open())while(offset<coordinates.Length)
            {
                var length=(int)coordinates[offset++];
                Point ReadPoint(){var x=coordinates[offset++];var y=coordinates[offset++];return new(x/1e9,y/1e9);}
                context.BeginFigure(ReadPoint(),shape.Polygon,shape.Polygon);
                var points=new Point[length-1];for(var i=0;i<points.Length;i++)points[i]=ReadPoint();
                context.PolyLineTo(points,true,false);
            }
            geometry.Freeze();decoded.Add(shape,geometry);return geometry;
        }
    }
}
