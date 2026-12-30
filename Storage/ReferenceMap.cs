using System;
using System.IO;
using System.Numerics;

namespace TrackLab;

// The map is a local editor aid. No image, path or transform belongs in a .tracklab file.
internal readonly record struct ReferenceMap(float X,float Y,float MetresPerPixel,float Rotation,float Opacity)
{
    internal Vector2 Centre=>new(X,Y);
    internal bool Valid=>X is >= -100000 and <= 100000 && Y is >= -100000 and <= 100000 &&
        MetresPerPixel is >= .01f and <= 100 && Rotation is >= -360 and <= 360 && Opacity is >= .1f and <= 1;
    internal ReferenceMap Calibrate(Vector2 a,Vector2 b,float metres)
    {
        float measured=Vector2.Distance(a,b);
        if(measured<.01f || !(metres>0)) throw new ArgumentOutOfRangeException(nameof(metres));
        float factor=metres/measured;
        var centre=a+(Centre-a)*factor;
        var next=this with {X=centre.X,Y=centre.Y,MetresPerPixel=MetresPerPixel*factor};
        if(!next.Valid) throw new ArgumentOutOfRangeException(nameof(metres));
        return next;
    }
}

internal sealed class ReferenceMaps(string profile)
{
    // One file per venue. Always derive a safe leaf name even for a hand-edited project.
    readonly string folder=Path.Combine(profile,"MapReferences");
    internal const int Limit=32*1024*1024;
    string FileFor(string key)
    {
        if(key!=Heathrow.Id && key!=Antwerp.Id && key!=Snetterton.Id && key!=Kyalami.Id && key!=Suzuka.Id && key!=Kestrel.Id &&
            key!=Indianapolis.Id && key!=Daytona.Id && key!=Fiorano.Id && key!=Monza.Id && key!=Lommel.Id &&
            key!=BrandsHatch.Id && key!=Donington.Id &&
            !(key.Length==70 && key.StartsWith("local-",StringComparison.Ordinal)
            && key.AsSpan(6).IndexOfAnyExcept("0123456789ABCDEF".AsSpan()) < 0))
            throw new InvalidDataException("Invalid map key");
        return Path.Combine(folder,key+".map");
    }

    // Check dimensions before giving compressed files to the image decoder.
    internal static bool CheckDimensions(ReadOnlySpan<byte> data)
    {
        static void Check(uint w,uint h)
        {
            if(w is 0 or >4096 || h is 0 or >4096) throw new InvalidDataException();
        }
        if(data.Length>=24 && data.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]) &&
            data.Slice(12,4).SequenceEqual("IHDR"u8))
        {
            Check(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[16..]),
                  System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[20..]));
            return true;
        }
        if(data.Length>4 && data[0]==255 && data[1]==216)
        {
            int p=2;
            while(p+3<data.Length && data[p++]==255)
            {
                while(p+3<data.Length && data[p]==255) p++;
                int marker=data[p++];
                int size=data[p]*256+data[p+1];
                if(size<2 || p+size>data.Length || marker is 218 or 217) break;
                if(marker is 192 or 193 or 194 && size>=8)
                {
                    Check((uint)(data[p+5]*256+data[p+6]),(uint)(data[p+3]*256+data[p+4]));
                    return false;
                }
                p+=size;
            }
        }
        throw new InvalidDataException("Unsupported image");
    }

    internal void Forget(string key)=>File.Delete(FileFor(key));
    internal bool Exists(string key)=>File.Exists(FileFor(key));

    internal void Save(string key,ReferenceMap map,byte[] image)
    {
        if(!map.Valid || image.Length is 0 or >Limit) throw new InvalidDataException("Invalid reference");
        string path=FileFor(key);
        Directory.CreateDirectory(folder);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new BinaryWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
            {
                output.Write(1);
                output.Write(map.X); output.Write(map.Y);
                output.Write(map.MetresPerPixel); output.Write(map.Rotation); output.Write(map.Opacity);
                output.Write(image);
            }
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    internal (ReferenceMap Map,byte[] Image) Read(string key)
    {
        using var stream=File.OpenRead(FileFor(key));
        using var reader=new BinaryReader(stream);
        if(stream.Length is <=24 or >Limit+24 || reader.ReadInt32()!=1)
            throw new InvalidDataException("Unknown map format");
        var map=new ReferenceMap(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
        if(!map.Valid) throw new InvalidDataException("Invalid map calibration");
        byte[] image=new byte[(int)stream.Length-24];
        stream.ReadExactly(image);
        return (map,image);
    }
}
