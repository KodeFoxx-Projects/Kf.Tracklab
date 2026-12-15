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
        var circuit=Examples.All().Single(c=>c.Name=="Ardenne Park");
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

    // Each stage runs in a new disposable profile. Only the two .tracklab files
    // cross machines. The return stage needs just windows.tracklab.
    public static void Exchange(string stage,string directory,string profile)
    {
        var original=Fixture();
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
            CheckPortable(File.ReadAllText(path));
            Compare(preview,name);
            return preview;
        }

        var outgoing=Reload(original.Name);
        if (stage!="create")
        {
            string input=stage=="relay"?"mac.tracklab":"windows.tracklab";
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
            string path=Path.Combine(directory,stage=="create"?"mac.tracklab":"windows.tracklab");
            ProjectStore.ExportCircuit(outgoing,path);
            Preview(path,outgoing.Name);
        }
        Console.WriteLine($"Circuit exchange {stage} passed on {RuntimeInformation.RuntimeIdentifier} · {original.Points.Count} corners, signed banking, elevation, custom kerbs and pinned pit lane.");
    }

    public static void Run(string root)
    {
        Directory.CreateDirectory(root);
        var a = new ProjectStore(Path.Combine(root,"Mac"));
        var b = new ProjectStore(Path.Combine(root,"Windows"));
        var flat = Examples.All()[0].Points;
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
            raw.Replace("\"banking\": -12.5","\"banking\": 18.5"),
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
