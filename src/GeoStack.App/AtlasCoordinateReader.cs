// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
namespace GeoStack.App;

public sealed partial class NativeAtlasPilot
{
    // Preserve the wire format and full double precision without allocating a separate array per vertex.
    private sealed record PackedFeature(int Lod,string Kind,bool Polygon,Point[][] Paths);
    private sealed record PackedPackage(int Schema,string Id,double[] Coverage,PackedFeature[] Features,Place[] Labels);
    private static readonly JsonSerializerOptions coordinateOptions=CreateCoordinateOptions();
    private static JsonSerializerOptions CreateCoordinateOptions()
    {
        var options=new JsonSerializerOptions();options.Converters.Add(new CoordinateConverter());return options;
    }
    private sealed class CoordinateConverter : JsonConverter<Point>
    {
        public override Point Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)
        {
            if(reader.TokenType!=JsonTokenType.StartArray || !reader.Read() || reader.TokenType!=JsonTokenType.Number || !reader.TryGetDouble(out var x) ||
                !reader.Read() || reader.TokenType!=JsonTokenType.Number || !reader.TryGetDouble(out var y) || !reader.Read() || reader.TokenType!=JsonTokenType.EndArray ||
                !double.IsFinite(x) || !double.IsFinite(y) || x<-.001 || x>1.001 || y<-.001 || y>1.001)
                throw new InvalidDataException("Invalid pilot coordinate");
            return new(x,y);
        }
        public override void Write(Utf8JsonWriter writer,Point value,JsonSerializerOptions options)=>throw new NotSupportedException();
    }
}
