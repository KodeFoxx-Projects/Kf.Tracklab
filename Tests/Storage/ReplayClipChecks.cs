using TrackLab;

internal static class ReplayClipChecks
{
    static void Check(bool success,string detail)
    {
        if(!success) throw new InvalidDataException("Replay storage · "+detail);
    }

    static void Reject(Action operation,string detail)
    {
        try { operation(); }
        catch(Exception e) when(ReplayClips.CanReadError(e)) { return; }
        throw new InvalidDataException("Replay storage accepted "+detail);
    }

    internal static void Run(string root)
    {
        string profile=Path.Combine(root,"replay-checks");
        string gallery=Path.Combine(profile,"Replays");
        var writer=new ReplayClips(profile);
        string layout=new('B',64);
        Guid Save(ReplayClips store,string name,double seconds,byte[] data)=>
            store.Save(name,layout,"Silver Narrows","GT",2,"Mirage LM",seconds,data);

        Check(writer.Browse().Count==0 && !Directory.Exists(profile),"empty lookup is read only");
        Reject(()=>Save(writer,"../outside",2,[1]),"path label");
        Reject(()=>Save(writer,"C:\\example",2,[1]),"drive label");
        Reject(()=>Save(writer," ",2,[1]),"empty label");
        Reject(()=>Save(writer,new string('x',ReplayClips.NameLength+1),2,[1]),"oversized label");
        Reject(()=>Save(writer,"empty",2,[]),"empty tape");
        Reject(()=>Save(writer,"too long",100.01,[1]),"excessive interval");
        Reject(()=>Save(writer,"invalid",double.NaN,[1]),"non-finite interval");
        Reject(()=>Save(writer,"huge",2,new byte[ReplayClips.MaxBytes+1]),"oversized tape");
        string blocked=Path.Combine(root,"blocked-replay-folder");
        File.WriteAllText(blocked,"test");
        Reject(()=>Save(new ReplayClips(blocked),"blocked",2,[1]),"blocked folder");

        byte[] bytes=new byte[ReplayClips.MaxBytes];
        new Random(209).NextBytes(bytes);
        var first=Save(writer,"Départ",100,bytes);
        var reader=new ReplayClips(profile);
        var item=reader.Browse().Single();
        Check(item.Id==first && item.Info is {Name:"Départ",Track:"Silver Narrows",Car:"GT",Model:"Mirage LM",
            Variant:2,Duration:100,Bytes:ReplayClips.MaxBytes} && item.Info.Layout==layout &&
            reader.Load(item).SequenceEqual(bytes),"8 MiB / 100 second boundary, metadata and byte identity");
        string file=Directory.GetFiles(gallery).Single();
        Check(Path.GetFileName(file)==first.ToString("N")+".tlclip","opaque filename");
        using(var stream=File.OpenRead(file))
        using(var packet=new BinaryReader(stream))
        {
            stream.Position=8;
            string header=System.Text.Encoding.UTF8.GetString(packet.ReadBytes(packet.ReadInt32()));
            Check(!header.Contains(profile) && !header.Contains("reference",StringComparison.OrdinalIgnoreCase),
                "private paths excluded from metadata");
        }
        reader.Rename(item,"Final lap");
        Reject(()=>writer.Delete(item),"stale delete after rename");
        Reject(()=>writer.Rename(item,"Stale"),"stale rename after edit");
        var renamed=writer.Browse().Single();
        Check(renamed.Id==first && renamed.Info?.Name=="Final lap" &&
            renamed.Info.CreatedUtc==item.Info!.CreatedUtc && writer.Load(renamed).SequenceEqual(bytes),
            "rename preserves identity, date and tape");
        var second=Save(writer,"Final lap",1,[42]);
        Check(second!=first && reader.Browse().Count==2,"duplicate titles preserve both recordings");
        writer.Delete(renamed);
        Reject(()=>reader.Load(renamed),"removed clip");
        var remaining=reader.Browse().Single();
        Check(remaining.Id==second,"delete only selected item");
        file=Directory.GetFiles(gallery).Single();
        var data=File.ReadAllBytes(file);
        data[^1]^=1;
        File.WriteAllBytes(file,data);
        Reject(()=>reader.Load(remaining),"damaged tape");
        Reject(()=>reader.Rename(remaining,"Unsafe"),"rename damaged tape");
        data[4]=255;
        File.WriteAllBytes(file,data);
        Check(reader.Browse().Single() is {Info:null,Error:"Different replay version"},"unknown format");
        data[4]=1;
        Array.Fill(data,(byte)255,8,4);
        File.WriteAllBytes(file,data);
        Check(reader.Browse().Single().Info==null,"invalid header size");
        File.WriteAllBytes(file,[0]);
        var bad=reader.Browse().Single();
        Check(bad.Info==null && bad.Error.Length>0,"truncated file");
        reader.Delete(bad);
        File.WriteAllText(Path.Combine(gallery,"other.tlclip"),"unrelated file");
        for(int i=0;i<ReplayClips.Capacity;i++) Save(writer,"Lap "+i,1,[1]);
        Reject(()=>Save(writer,"overflow",1,[1]),"129th recording");
        Check(reader.Browse().Count==ReplayClips.Capacity && !Directory.EnumerateFiles(gallery,"*.tmp").Any(),
            "128 clips retained, other files ignored, no partial writes");
        Console.WriteLine("Replay storage passed · restart boundary, corruption, limits, rename and deletion");
    }
}
