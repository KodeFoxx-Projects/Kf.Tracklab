using Godot;
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

internal static class PostcardCache
{
    internal const int Width=512,Height=256;
    const int DiskLimit=72;
    internal sealed record Result(byte[]? Pixels=null,PostcardScene? Scene=null,string? Error=null);

    // Stable across launches and copies. Hash only the scene inputs, never a
    // track title, user identifier, path, reference photo or private map.
    internal static ulong Key(Circuit course)
    {
        ulong hash=14695981039346656037;
        void Add(uint x)=>hash=unchecked((hash^x)*1099511628211);
        void Float(float x)=>Add(BitConverter.SingleToUInt32Bits(x));
        Add(6); // Road slabs, repairs and different aggregates.
        Add(course.VenueId switch { Antwerp.Id=>1, Heathrow.Id=>2, Snetterton.Id=>3, Kyalami.Id=>4, Suzuka.Id=>5, Kestrel.Id=>6, Monza.Id=>7, Fiorano.Id=>8, Lommel.Id=>9, Daytona.Id=>10, Indianapolis.Id=>11, BrandsHatch.Id=>12, Donington.Id=>13, _=>0 });
        Add(course.Closed?1u:0); Add(course.Forest?1u:0); Float(course.Width);
        if(course.DirtCourse) Add(0x75);
        if(course.Speedway!=SpeedwayRoute.None && course.Speedway!=course.LegacySpeedway())
            Add(0x700u+(uint)course.Speedway);
        if(course.WoodlandStyle!=TreeStyle.Auto) Add(0x600u+(uint)course.WoodlandStyle);
        // Geometry.Build still places pit lanes on legacy PitEnabled=false saves.
        if(course.Closed) { Add((uint)course.PitSide); Add((uint)course.PitSegment); }
        if(course.StartDistance is float start) { Add(0x71); Float(start); }
        if(course.PitEntryDistance is float entry) { Add(0x72); Float(entry); Float(course.PitExitDistance??0); }
        Add(course.AutoKerbs?1u:0); Add((uint)course.Pattern);
        Add(course.KerbStripe??Circuit.DefaultStripe);
        Add(course.KerbBand??Circuit.DefaultBand);
        Add(course.KerbAccent??Circuit.DefaultAccent);
        Add(course.KerbEmblem?1u:0);
        if(course.KerbEmblem) Add((uint)course.KerbMark);
        Add((uint)course.Flag);
        Add((uint)(course.Paving==RoadFinish.Auto ? course.VenuePaving : course.Paving));
        if(course.PatchSeed!=0) Add(0x200u+course.PatchSeed);
        if(RoadPaving.UsesRepairs(course)) Add(0x802u);
        if(course.DressingSeed!=0) Add(0x400u+course.DressingSeed);
        if(course.Land is {} land) foreach(char c in land.Code) Add(c);
        if(course.Sculpt!=null) foreach(var edit in course.Sculpt)
        {
            Add((uint)edit.Tool); Float(edit.X); Float(edit.Y); Float(edit.Radius);
            Float(edit.Strength); Float(edit.Target);
        }
        Add((uint)course.Points.Count);
        foreach(var p in course.Points)
        {
            Float(p.X); Float(p.Y); Float(p.Radius); Float(p.Elevation); Float(p.Banking);
            if(p.Width is float width) { Add(0x73); Float(width); }
            if(p.WaterBridge) Add(0x74);
            if(p.JumpBar) Add(0x76);
            Add((uint)p.Kerb);
            Add(p.LeftBarrier is { } left?(uint)left+1:0);
            Add(p.RightBarrier is { } right?(uint)right+1:0);
            if(p.Runoff!=RunoffMode.Auto) Add(0x100u+(uint)p.Runoff);
            if(p.Paving!=RoadFinish.Auto) Add(0x300u+(uint)p.Paving+6*(uint)p.Strip);
            if(p.VenuePaving!=RoadFinish.Auto) Add(0x500u+(uint)p.VenuePaving);
        }
        Add((uint)(course.Props?.Count??0));
        if(course.Props is {Count:>0} || course.Rivers is {Count:>0}) Add(1); // Designer surfaces and framing.
        if(course.Props!=null)
            foreach(var p in course.Props)
            {
                Add((uint)p.Kind); Float(p.X); Float(p.Y); Float(p.Angle);
                Float(p.Width??0); Float(p.Length??0);
                if(p.Shape!=WaterShape.Classic) Add(0x750u+(uint)p.Shape);
                if(p.Kind==PropKind.Tree) Add(0x700u+(p.TreeVariant??255u));
            }
        if(course.Rivers!=null)
            foreach(var river in course.Rivers)
            {
                Add((uint)river.Count);
                foreach(var point in river) { Float(point.X); Float(point.Y); Float(point.Width); }
            }
        return hash;
    }

    static string FileName(string folder,ulong key)=>Path.Combine(folder,$"circuit-{key:x16}.png");

    internal static Task<Result> Fetch(string folder,ulong key,Circuit course)=>Task.Run(()=>
    {
        if(course.PrivatePreview) return new Result(Error:"Private preview");
        string path=FileName(folder,key);
        try
        {
            // Validate dimensions before decoding a damaged cache entry.
            if(new FileInfo(path) is { Exists:true, Length:>32 and <1048576 })
            {
                var bytes=File.ReadAllBytes(path);
                if(BinaryPrimitives.ReadUInt64BigEndian(bytes)==0x89504e470d0a1a0a &&
                    BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16))==Width &&
                    BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20))==Height)
                {
                    using var image=new Image();
                    if(image.LoadPngFromBuffer(bytes)==Error.Ok && image.GetWidth()==Width && image.GetHeight()==Height)
                    {
                        image.Convert(Image.Format.Rgba8);
                        try { File.SetLastWriteTimeUtc(path,DateTime.UtcNow); }
                        catch(IOException) {} catch(UnauthorizedAccessException) {}
                        return new Result(Pixels:image.GetData());
                    }
                }
            }
        }
        catch(Exception) { /* Cache misses, corrupt files and read-only profiles can still render. */ }
        try { return new Result(Scene:PostcardScene.Build(course)); }
        catch(Exception e) { return new Result(Error:e.GetType().Name); }
    });

    internal static Task<string?> Store(string folder,ulong key,byte[] pixels)=>Task.Run(()=>
    {
        string final=FileName(folder,key),temp=final+"."+System.Environment.ProcessId+".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            using var image=Image.CreateFromData(Width,Height,false,Image.Format.Rgba8,pixels);
            var png=image.SavePngToBuffer();
            if(png.Length==0) return "Empty image";
            File.WriteAllBytes(temp,png);
            File.Move(temp,final,true);
            foreach(var old in new DirectoryInfo(folder).EnumerateFiles("circuit-????????????????.png")
                .Where(f=>f.Name.Length==28 && ulong.TryParse(f.Name.AsSpan(8,16),
                    NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out _))
                .OrderByDescending(f=>f.LastWriteTimeUtc).Skip(DiskLimit))
                old.Delete();
            return null;
        }
        catch(Exception e)
        {
            try { File.Delete(temp); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return e.GetType().Name;
        }
    });
}
