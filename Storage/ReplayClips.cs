using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrackLab;

// The file name is a local ID. User labels never participate in path resolution.
// Browsing reads only a bounded header. Verify the payload before playback or rename.
internal sealed class ReplayClips(string profile)
{
    internal const int NameLength=32, MaxBytes=8*1024*1024, Capacity=128, MaxSeconds=300;
    const int Version=1, HeaderLimit=4096;
    const uint Magic=0x50524C54; // TLRP
    readonly string folder=Path.Combine(profile,"Replays");

    internal sealed record Header(string Name,string Layout,string Track,string Car,int Variant,
        string Model,double Duration,DateTime CreatedUtc,int Bytes,string Digest,string Session="");
    internal sealed record Entry(Guid Id,Header? Info,string Error);

    public static bool CanReadError(Exception error)=>error is IOException or UnauthorizedAccessException
        or InvalidDataException or JsonException or NotSupportedException;

    static bool Label(string? s,int max)=>!string.IsNullOrWhiteSpace(s) && s.Length<=max &&
        !s.Any(c=>char.IsControl(c) || c is '/' or '\\' or ':');
    internal static bool ValidName(string? name)=>Label(name,NameLength);
    static bool Hex(string? value)=>value?.Length==64 && value.All(Uri.IsHexDigit);

    static bool Valid(Header h)=>ValidName(h.Name) && (h.Session=="" || Label(h.Session,128)) && Hex(h.Layout) && Label(h.Track,128) &&
        Label(h.Car,48) && h.Variant is >=0 and <32 && Label(h.Model,80) &&
        h.Duration is >0 and <=MaxSeconds && h.CreatedUtc.Kind==DateTimeKind.Utc &&
        h.Bytes is >0 and <=MaxBytes && Hex(h.Digest);

    string FileName(Guid id)=>Path.Combine(folder,id.ToString("N")+".tlclip");

    static void CheckLocal(string path)
    {
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Linked locations are unavailable.");
    }

    IEnumerable<Guid> Ids()
    {
        if(!Directory.Exists(folder)) yield break;
        CheckLocal(folder);
        foreach(var file in Directory.EnumerateFiles(folder,"*.tlclip"))
            if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out var id)) yield return id;
    }

    internal bool Full()=>Ids().Skip(Capacity-1).Any();

    internal List<Entry> Browse()
    {
        var result=new List<Entry>();
        foreach(var id in Ids().Take(Capacity))
        {
            try { result.Add(new(id,Read(id,false).info,"")); }
            catch(NotSupportedException) { result.Add(new(id,null,"Different replay version")); }
            catch(Exception e) when(CanReadError(e)) { result.Add(new(id,null,"Damaged or missing clip")); }
        }
        return result.OrderByDescending(c=>c.Info?.CreatedUtc).ThenBy(c=>c.Id).ToList();
    }

    (Header info,byte[] data) Read(Guid id,bool load)
    {
        CheckLocal(folder);
        var path=FileName(id);
        CheckLocal(path);
        using var stream=File.OpenRead(path);
        using var reader=new BinaryReader(stream);
        if(reader.ReadUInt32()!=Magic) throw new InvalidDataException();
        if(reader.ReadInt32()!=Version) throw new NotSupportedException();
        int n=reader.ReadInt32();
        if(n is <=0 or >HeaderLimit) throw new InvalidDataException();
        var info=JsonSerializer.Deserialize<Header>(reader.ReadBytes(n));
        if(info==null || !Valid(info) || stream.Length-stream.Position!=info.Bytes) throw new InvalidDataException();
        if(!load) return (info,[]);
        byte[] data=reader.ReadBytes(info.Bytes);
        if(data.Length!=info.Bytes || Convert.ToHexString(SHA256.HashData(data))!=info.Digest)
            throw new InvalidDataException();
        return (info,data);
    }

    public byte[] Load(Entry entry)
    {
        var clip=Read(entry.Id,true);
        if(clip.info!=entry.Info) throw new InvalidDataException();
        return clip.data;
    }

    public Guid Save(string name,string layout,string track,string car,int variant,string model,double duration,byte[] data,string session="")
    {
        if(data.Length is 0 or >MaxBytes || Full()) throw new InvalidDataException();
        var info=new Header(name.Trim(),layout,track,car,variant,model,duration,
            DateTime.UtcNow,data.Length,Convert.ToHexString(SHA256.HashData(data)),session);
        var id=Guid.NewGuid();
        Write(id,info,data,false);
        return id;
    }

    public void Rename(Entry entry,string name)
    {
        if(entry.Info==null) throw new InvalidDataException();
        Write(entry.Id,entry.Info with {Name=name.Trim()},Load(entry),true);
    }

    void Write(Guid id,Header info,byte[] data,bool replace)
    {
        if(!Valid(info)) throw new InvalidDataException();
        byte[] header=JsonSerializer.SerializeToUtf8Bytes(info);
        if(header.Length>HeaderLimit) throw new InvalidDataException();
        Directory.CreateDirectory(folder);
        CheckLocal(folder);
        string temporary=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var output=new BinaryWriter(File.Open(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
            {
                output.Write(Magic);
                output.Write(Version);
                output.Write(header.Length);
                output.Write(header);
                output.Write(data);
            }
            File.Move(temporary,FileName(id),replace);
        }
        finally { File.Delete(temporary); }
    }

    public void Delete(Entry entry)
    {
        CheckLocal(folder);
        if(entry.Info!=null && Read(entry.Id,false).info!=entry.Info) throw new InvalidDataException();
        string file=FileName(entry.Id);
        CheckLocal(file);
        File.Delete(file);
    }
}
