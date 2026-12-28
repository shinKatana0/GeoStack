// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.IO;
namespace GeoStack.App;

// Keep the expanded input budget while allowing System.Text.Json to consume decompressed data incrementally.
// This avoids simultaneously retaining an expanded MemoryStream and a parser copy of the complete package.
internal sealed class AtlasPackageStream(Stream source) : Stream
{
    private long consumed;
    private int Count(int count)
    {
        consumed+=count;
        if(consumed>64*1024*1024)throw new InvalidDataException("Pilot expanded package is too large");
        return count;
    }
    public override int Read(byte[] buffer,int offset,int count)=>Count(source.Read(buffer,offset,count));
    public override int Read(Span<byte> buffer)=>Count(source.Read(buffer));
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        =>Count(await source.ReadAsync(buffer,token).ConfigureAwait(false));
    public override async Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken token)
        =>Count(await source.ReadAsync(buffer,offset,count,token).ConfigureAwait(false));
    public override bool CanRead=>true;
    public override bool CanSeek=>false;
    public override bool CanWrite=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position {get=>consumed;set=>throw new NotSupportedException();}
    public override void Flush() { }
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
}
