using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using TrackLab;

static class CircuitTransferChecks
{
    static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidDataException(reason);
    }

    static Circuit Fixture()
    {
        var circuit=Examples.All().Single(c=>c.Name=="Briarfall Park");
        // Keep this a legacy file with no land, prop or paving extensions.
        circuit.Sculpt=null;
        circuit.Props=null;
        circuit.Points=circuit.Points.Select(k=>k with { Paving=default,Strip=default }).ToList();
        circuit.Name="Café de Spa";
        circuit.Forest=true;
        circuit.AutoKerbs=false;
        circuit.PitSegment=0;
        circuit.PitSide=-1;
        circuit.Points[1]=circuit.Points[1] with { Elevation=27.5f, Kerb=KerbMode.Both, Banking=-12.5f };
        circuit.Points[3]=circuit.Points[3] with { Kerb=KerbMode.Right, Banking=7.5f };
        return circuit;
    }

    static void CheckPortable(string raw)
    {
        using var json=JsonDocument.Parse(raw);
        var circuit=json.RootElement.GetProperty("circuit");
        static IEnumerable<string> Keys(JsonElement value)=>
            value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal);
        Check(Keys(json.RootElement).SequenceEqual(["circuit","version"]) &&
            Keys(circuit).SequenceEqual(["autoKerbs","closed","forest","name","pitEnabled","pitSegment","pitSide","points","width"]),
            "Unexpected fields in portable circuit");
        foreach (var point in circuit.GetProperty("points").EnumerateArray())
            Check(Keys(point).All(key=>key is "x" or "y" or "radius" or "kerb" or "elevation" or "banking"),
                "Unexpected fields in portable corner");
    }

    static Circuit Lakeside()
    {
        var c=LandRecipe.Create(LandPreset.Lakeside,41).NewCircuit();
        c.Closed=true;
        c.Width=16;
        c.PitSegment=0;
        float y=c.Props![0].Y;
        Knot Point(float x,float z)=>new(x,z,85,Elevation:LandRecipe.Ground(c,new(x,z)));
        c.Points=[Point(-520,y+400),Point(520,y+400),Point(520,y),Point(-520,y)];
        Check(WaterBridge.TryBuild(c,2,out var built,out var error),error);
        built.Name=LandscapeStamp(built,Geometry.Build(built));
        return built;
    }

    // Carry the sender's sample results in the fixture name. Compare to the
    // local generator without shipping a second format or requiring identical
    // floating-point bits on Intel and Apple silicon.
    static string LandscapeStamp(Circuit c,Layout layout)
    {
        uint hash=2166136261;
        void Add(float value)=>hash=unchecked((hash^(uint)(int)MathF.Round(value*10))*16777619);
        foreach(var prop in c.Props!)
        {
            Check(LandRecipe.OnWater(c,new(prop.X,prop.Y)),"Missing water at lake centre");
            Add(LandRecipe.Ground(c,new(prop.X,prop.Y)));
        }
        Check(layout.Road.Any(s=>s.OnBridge && LandRecipe.OnWater(c,s.Position)),"Missing lake crossing");
        Add(layout.Length);
        for(int i=0;i<16;i++)
        {
            var s=layout.Road[i*(layout.Road.Length-1)/16];
            Add(s.Position.X); Add(s.Position.Y); Add(s.Height);
            Add(LandRecipe.Ground(c,s.Position));
            Add(s.OnBridge?1:0);
        }
        return $"Lakeside {hash:X8}";
    }

    // Only the two portable circuits cross machines, never their profiles.
    public static void Exchange(string stage,string directory,string profile)
    {
        ExchangeCircuit(stage,directory,profile,Fixture(),"");
        ExchangeCircuit(stage,directory,Path.Combine(profile,"seeded"),Lakeside(),"-lakeside");
    }

    static void ExchangeCircuit(string stage,string directory,string profile,Circuit original,string suffix)
    {
        var store=new ProjectStore(profile);
        store.Save(original);
        static string Lookup(string name)=>name.ToUpperInvariant().Normalize(NormalizationForm.FormD);
        void Compare(Circuit actual,string name)
        {
            Check(Lookup(actual.Name)==Lookup(name),"Wrong circuit name at "+stage);
            Check(actual.Points.SequenceEqual(original.Points) && actual.Closed==original.Closed &&
                actual.Forest==original.Forest && actual.Width==original.Width && actual.AutoKerbs==original.AutoKerbs &&
                actual.PitEnabled==original.PitEnabled && actual.PitSegment==original.PitSegment &&
                actual.PitSide==original.PitSide,"Circuit content changed at "+stage);
            var layout=Geometry.Build(actual);
            Check(layout.Conflict==null && layout.Pit.Length>1 && layout.PitSegment==original.PitSegment &&
                layout.PitSide==original.PitSide,"Circuit or pinned pit lane invalid at "+stage);
            if(original.Land!=null)
                Check(actual.Land==original.Land && actual.Props?.SequenceEqual(original.Props!)==true &&
                    LandscapeStamp(actual,layout)==original.Name,"Landscape changed at "+stage);
        }
        Circuit Reload(string name)
        {
            var loaded=new ProjectStore(profile).Load(Lookup(name)) ?? throw new Exception("Missing saved copy");
            Compare(loaded,name);
            return loaded;
        }
        Circuit Preview(string path,string name)
        {
            var preview=ProjectStore.PreviewImport(path);
            if(original.Land==null) CheckPortable(File.ReadAllText(path));
            Compare(preview,name);
            return preview;
        }

        var outgoing=Reload(original.Name);
        if (stage!="create")
        {
            string input=(stage=="relay"?"mac":"windows")+suffix+".tracklab";
            string path=Directory.EnumerateFiles(directory).SingleOrDefault(file=>
                Path.GetFileName(file).Equals(input,StringComparison.OrdinalIgnoreCase))
                ?? throw new FileNotFoundException("Missing "+input);
            var preview=Preview(path,stage=="relay"?original.Name:original.Name+" copy");
            Check(store.ListNames().SequenceEqual([original.Name]) && store.LoadSession()==null,"Preview modified profile");
            Check(store.SaveCopy(preview,Lookup(original.Name))==null,"Overwrote original name");
            var copy=store.SaveCopy(preview,store.SuggestCopyName(preview.Name))
                ?? throw new Exception("Could not import a separate circuit");
            outgoing=Reload(copy.Name);
            Reload(original.Name);
            Check(store.ListNames().Length==2 && store.LoadSession()==null,"Unexpected library changes");
        }
        if (stage!="verify")
        {
            string path=Path.Combine(directory,(stage=="create"?"mac":"windows")+suffix+".tracklab");
            ProjectStore.ExportCircuit(outgoing,path);
            Preview(path,outgoing.Name);
        }
        Console.WriteLine($"Circuit exchange {stage} passed on {RuntimeInformation.RuntimeIdentifier} · "+
            (original.Land==null?$"{original.Points.Count} corners, signed banking, elevation, custom kerbs and pinned pit lane.":$"{original.Name}, {original.Land.Code}, water and bridge."));
    }


    static void CheckScenery(string root)
    {
        var store=new ProjectStore(root);
        var original=Fixture();
        var road=Geometry.Build(original);
        var middle=road.Pit[road.Pit.Length/2];
        var p=middle.Position;
        original.Props=[new(PropKind.Grandstand,p.X,p.Y,33),new(PropKind.Tree,p.X,p.Y,0),
            new(PropKind.Pond,p.X,p.Y,75),new(PropKind.Lake,p.X+15,p.Y,17)];
        string legacy=Path.Combine(root,"legacy.tracklab");
        ProjectStore.ExportCircuit(original,legacy);
        var draft=ProjectStore.PreviewImport(legacy);
        Check(draft.Rivers==null && draft.Props!.All(prop=>prop.Width==null && prop.Length==null),
            "Legacy props keep default sizes");
        var history=new History();
        history.Push(draft);
        var props=draft.Props!;
        props[0]=props[0] with {Width=96,Length=31};
        props[2]=props[2] with {Width=5,Length=210};
        props[3]=props[3] with {Width=230,Length=63};
        RiverPoint Point(float along,float across,float width)
        {
            var f=middle.Tangent;
            var at=p+along*f+across*new System.Numerics.Vector2(-f.Y,f.X);
            return new(at.X,at.Y,width);
        }
        draft.Rivers=[[Point(-60,-120,2),Point(-30,60,12),Point(30,60,18),Point(60,-120,24)],
            [Point(-38,-60,120),Point(-35,-57,2)]];
        var undo=history.Undo(draft);
        Check(undo.Rivers==null && undo.Props!.SequenceEqual(original.Props!),"Undo restores default scenery");
        void Compare(Circuit c)
        {
            Check(c.Props!.SequenceEqual(props) && c.Rivers?.Count==2 &&
                c.Rivers.Zip(draft.Rivers).All(pair=>pair.First.SequenceEqual(pair.Second)) &&
                !ReferenceEquals(c.Rivers[0],draft.Rivers[0]),"Scenery changed or shared by reference");
            var layout=Geometry.Build(c);
            Check(layout.Road.SequenceEqual(road.Road) && layout.Pit.SequenceEqual(road.Pit) &&
                layout.Objects.SequenceEqual(props) && layout.Rivers[0].SequenceEqual(draft.Rivers[0]),
                "Decorations changed road or pit geometry");
        }
        Compare(history.Redo(undo));
        Compare(ProjectStore.NewLayout(draft));
        Check(store.SaveSession(draft),"Save river session");
        Compare(new ProjectStore(root).LoadSession()!);
        store.Save(draft);
        Compare(new ProjectStore(root).Load(draft.Name)!);
        string file=Path.Combine(root,"scenery.tracklab");
        new ReferenceMaps(root).Save(ProjectStore.VenueKey(draft),new(0,0,.5f,-17,.45f),"local underlay"u8.ToArray());
        ProjectStore.ExportCircuit(draft,file);
        string raw=File.ReadAllText(file);
        Check(!raw.Contains("local underlay") && !raw.Contains("metresPerPixel") && !raw.Contains("position"),
            "Reference data or derived vectors escaped into portable track");
        Compare(store.SaveCopy(ProjectStore.PreviewImport(file),"River copy")!);
        var rejected=draft.Copy();
        foreach(float invalid in new[]{float.NaN,float.PositiveInfinity,1.99f,512.01f})
        {
            rejected.Props![0]=props[0] with {Width=invalid};
            Check(!store.SaveSession(rejected),"Invalid width accepted");
            rejected.Props[0]=props[0] with {Length=invalid};
            Check(!store.SaveSession(rejected),"Invalid length accepted");
        }
        rejected.Props=props;
        void Reject(List<List<RiverPoint>> paths)
        {
            rejected.Rivers=paths;
            Check(!store.SaveSession(rejected),"Invalid watercourse accepted");
        }
        Reject([[new(0,0,20)]]);
        Reject([[new(0,0,20),new(.99f,0,20)]]);
        Reject([[new(0,0,20),new(5,0,120.1f)]]);
        Reject([[new(0,0,1.9f),new(5,0,20)]]);
        Reject([[new(0,0,20),new(float.NaN,0,20)]]);
        Reject([[new(0,0,20),new(24001,0,20)]]);
        Reject(Enumerable.Repeat(draft.Rivers[0],Watercourse.Paths+1).ToList());
        Reject([Enumerable.Range(0,Watercourse.Points+1).Select(i=>new RiverPoint(i,0,4)).ToList()]);
        Compare(store.LoadSession()!);
        Console.WriteLine("Scenery passed · legacy sizes, overlaps, two rivers, road/pit, history, copies and 16 limit checks.");
    }

    public static void Run(string root)
    {
        Directory.CreateDirectory(root);
        CheckScenery(Path.Combine(root,"scenery"));
        var a = new ProjectStore(Path.Combine(root,"Mac"));
        var b = new ProjectStore(Path.Combine(root,"Windows"));
        var flat = Fixture().Points.Select(k=>k with { Banking=0 }).ToArray();
        // The layout record key includes raw point JSON. A 0° design must
        // serialize identically to 0.1 so existing best laps remain discoverable.
        var old=flat.Select(k=>new{k.X,k.Y,k.Radius,k.Kerb,k.Elevation}).ToArray();
        Check(JsonSerializer.Serialize(flat)==JsonSerializer.Serialize(old),"Legacy record identity changed");
        var circuit=Fixture();
        a.Save(circuit);
        Check(a.Load(circuit.Name)?.Points[1].Banking==-12.5f,"Signed bank lost on save");
        string file = Path.Combine(root,"Circuit élève.tracklab");
        ProjectStore.ExportCircuit(circuit,file);
        string raw=File.ReadAllText(file);
        CheckPortable(raw);
        try { ProjectStore.ExportCircuit(new Circuit(),file); throw new Exception("Export replaced existing file"); }
        catch (IOException) { }
        Check(File.ReadAllText(file)==raw,"Export touched existing file");
        File.WriteAllText(file,raw.ReplaceLineEndings("\r\n"));
        var preview=ProjectStore.PreviewImport(file);
        Check(b.ListNames().Length==0 && b.LoadSession()==null,"Import preview changed profile");
        var copy=b.SaveCopy(preview,b.SuggestCopyName(preview.Name))!;
        string second=Path.Combine(root,"Windows return.tracklab");
        ProjectStore.ExportCircuit(copy,second);
        var restored=ProjectStore.PreviewImport(second);
        Check(restored.PitSegment==0 && restored.PitSide==-1 && restored.Points.SequenceEqual(circuit.Points) &&
            restored.Forest==circuit.Forest && restored.Width==circuit.Width && restored.AutoKerbs==circuit.AutoKerbs,
            "Portable round trip lost track settings");
        Check(a.SaveCopy(restored,circuit.Name)==null,"Imported copy replaced an existing track");
        File.Copy(file,file+".bak");
        foreach (string invalid in new[] { "{", raw.Replace("\"version\": 1","\"version\": 99"),
            raw.Replace("\"version\": 1","\"version\": 1, \"version\": 1"),
            raw.Replace("\"both\"","\"missing\""), raw.Replace("\"closed\": true","\"driver\": true"),
            raw.Replace("\"banking\": -12.5","\"banking\": 31.1"),
            raw.Replace("\"pitSide\": -1","\"pitSide\": 0"), raw + new string(' ',1024*1024) })
        {
            File.WriteAllText(file,invalid);
            try { ProjectStore.PreviewImport(file); throw new Exception("Invalid import read"); }
            catch (InvalidDataException) { }
        }

        string profile=Path.Combine(root,"recovery");
        var history = new ProjectStore(profile);
        var draft = new Circuit { Name="", Points=[new(0,0,40)] };
        Check(history.SaveSession(draft) && history.SaveSession(draft) && history.ListRevisions().Length==1,
            "Duplicate working copies");
        draft.Points.Add(new(130,20,20));
        Check(history.SaveSession(draft) && history.ListRevisions().Length==2,"Working history");
        string folder=Path.Combine(profile,"revisions");
        File.WriteAllText(Directory.GetFiles(folder).OrderDescending().First(),"{");
        var older=history.ListRevisions().Single().Circuit;
        Check(older.Name=="" && older.Points.Count==1 && history.LoadSession()!.Points.Count==2,
            "Unreadable latest snapshot hid older drafts or replaced session");
        Check(history.SaveCopy(older,history.SuggestCopyName(older.Name)) is { Name:"Untitled copy" } recovered &&
            history.Load(recovered.Name)!.Points.Count==1, "Restore unnamed draft as a copy");

        var deleted = new ProjectStore(Path.Combine(root,"removed"));
        deleted.Save(circuit);
        Check(deleted.SaveSession(circuit) && deleted.ListRevisions().Length==1,"Named design history");
        File.Delete(Directory.GetFiles(Path.Combine(root,"removed","circuits")).Single());
        Check(deleted.ListNames().Length==0 && deleted.ListRevisions().Length==0, "Deleted design resurrected");
        string yesterday=Path.Combine(folder,DateTime.UtcNow.AddDays(-1).Ticks.ToString("D19")+"-d.json");
        File.Copy(Directory.GetFiles(folder).Order().First(),yesterday);
        for (int i=0; i<ProjectStore.RevisionLimit*2; ++i)
        {
            draft.Points[0]=new(i,0,20);
            Check(history.SaveSession(draft),"Save new revision");
        }
        Check(Directory.GetFiles(folder).Length<=ProjectStore.RevisionLimit && File.Exists(yesterday),
            "History retention must protect previous days and stay bounded");
        Check(history.ListRevisions().First().Circuit.Points[0]==draft.Points[0],"Most recent edit missing");
        var blocked=new ProjectStore(Path.Combine(root,"blocked"));
        Directory.CreateDirectory(Path.Combine(root,"blocked"));
        File.WriteAllText(Path.Combine(root,"blocked","revisions"),"blocked");
        Check(blocked.SaveSession(draft) && blocked.LoadSession()!=null,"Revision failure lost current draft");
        Console.WriteLine("Portable circuits and bounded autosave history passed.");
    }
}
