// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Binary;
using System.Text;

namespace GeoStack.Core;

internal static class ExchangeZip
{
    private static void Need(bool ok){if(!ok)throw new ExchangeException("E_ZIP");}
    internal static Dictionary<string,uint> Validate(string path)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        using var reader=new BinaryReader(file,Encoding.UTF8,true);
        var tailLength=(int)Math.Min(file.Length,65557);file.Position=file.Length-tailLength;var tail=reader.ReadBytes(tailLength);var end=-1;
        for(var i=tail.Length-22;i>=0;i--)if(BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i))==0x06054b50 && i+22+BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i+20))==tail.Length){end=i;break;}
        Need(end>=0);var e=tail.AsSpan(end);Need(BinaryPrimitives.ReadUInt16LittleEndian(e[4..])==0&&BinaryPrimitives.ReadUInt16LittleEndian(e[6..])==0);
        var count=BinaryPrimitives.ReadUInt16LittleEndian(e[10..]);Need(count!=65535&&count==BinaryPrimitives.ReadUInt16LittleEndian(e[8..]));
        if(count>10003)throw new ExchangeException("E_LIMIT");
        var size=BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);var offset=BinaryPrimitives.ReadUInt32LittleEndian(e[16..]);Need((long)offset+size==file.Length-tail.Length+end);
        file.Position=offset;var result=new Dictionary<string,uint>(StringComparer.Ordinal);
        for(var i=0;i<count;i++)
        {
            Need(reader.ReadUInt32()==0x02014b50);reader.ReadUInt16();var version=reader.ReadUInt16();var flags=reader.ReadUInt16();var method=reader.ReadUInt16();reader.ReadUInt32();var crc=reader.ReadUInt32();var compressed=reader.ReadUInt32();var uncompressed=reader.ReadUInt32();var nameLength=reader.ReadUInt16();var extraLength=reader.ReadUInt16();var commentLength=reader.ReadUInt16();var disk=reader.ReadUInt16();reader.ReadUInt16();reader.ReadUInt32();var local=reader.ReadUInt32();
            Need(version<45&&(flags&1)==0&&method is 0 or 8&&disk==0&&compressed!=uint.MaxValue&&uncompressed!=uint.MaxValue&&local<offset);
            var rawName=reader.ReadBytes(nameLength);Need(rawName.Length==nameLength&&rawName.All(b=>b<128));var name=Encoding.ASCII.GetString(rawName);var extra=reader.ReadBytes(extraLength);CheckExtra(extra);Need(reader.ReadBytes(commentLength).Length==commentLength);var next=file.Position;
            file.Position=local;Need(reader.ReadUInt32()==0x04034b50);Need(reader.ReadUInt16()==version&&reader.ReadUInt16()==flags&&reader.ReadUInt16()==method);reader.ReadUInt32();var localCrc=reader.ReadUInt32();var localCompressed=reader.ReadUInt32();var localUncompressed=reader.ReadUInt32();var localNameLength=reader.ReadUInt16();var localExtraLength=reader.ReadUInt16();Need(reader.ReadBytes(localNameLength).SequenceEqual(rawName));CheckExtra(reader.ReadBytes(localExtraLength));
            Need(file.Position+compressed<=offset);if((flags&8)==0)Need(localCrc==crc&&localCompressed==compressed&&localUncompressed==uncompressed);
            else Need((localCrc==0||localCrc==crc)&&(localCompressed==0||localCompressed==compressed)&&(localUncompressed==0||localUncompressed==uncompressed));
            // Duplicate paths receive the more precise archive-duplicate error in the caller.
            result.TryAdd(name,crc);file.Position=next;
        }
        Need(file.Position==(long)offset+size);return result;
    }
    private static void CheckExtra(byte[] data)
    {
        var i=0;while(i<data.Length){Need(i+4<=data.Length);var id=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i));var length=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i+2));Need(id!=1&&i+4+length<=data.Length);i+=4+length;}
    }
    internal static uint Crc32(byte[] bytes)
    {
        uint crc=0xffffffff;foreach(var b in bytes){crc^=b;for(var bit=0;bit<8;bit++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return ~crc;
    }
}
