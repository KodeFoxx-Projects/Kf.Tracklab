using System.Text.Json;
using TrackLab;

var temp = Directory.CreateTempSubdirectory("tracklab-storage-");
try
{
    var root = temp.FullName;
    if (args.Length != 0)
    {
        if (args is not ["--circuit-exchange", "create" or "relay" or "verify", var directory] ||
            string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Expected --circuit-exchange create|relay|verify <directory>");
        try { CircuitTransferChecks.Exchange(args[1], Path.GetFullPath(directory), root); }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine($"Circuit exchange {args[1]} failed · {ex.Message}");
            Environment.ExitCode=1;
        }
        return;
    }
    FrameTimingChecks.Run();
    PendingLogChecks.Run(root);
    ReplayClipChecks.Run(root);
    SessionComparisonChecks.Run();
    TestVenueLayouts(Path.Combine(root,"venues"));
    TelemetryChecks.Run(root);
    var store = new ProjectStore(root);
    Check(store.ListNames().Length == 0 && store.LoadSession() is null, "First launch");

    var c = Examples.All()[0];
    c.Name = "../Café/CON:*?";
    c.AutoKerbs = false;
    c.PitSide = -1;
    c.PitSegment = 2;
    c.Points[0] = c.Points[0] with { Kerb = KerbMode.Both, Radius = 10.25f, Elevation = 80.5f };
    store.Save(c);
    var loaded = store.Load("  ../cafe\u0301/con:*?  ");
    Check(loaded is { Closed: true, AutoKerbs: false, PitSide: -1, PitSegment: 2 } &&
        loaded.Points.SequenceEqual(c.Points), "Named round trip and Unicode lookup");
    var path = Directory.GetFiles(Path.Combine(root, "circuits"), "*.json").Single();
    var json = File.ReadAllText(path);
    Check(json.Contains("\"both\"") && !json.Contains("position"), "Human-readable kerbs, no derived data");
    Check(!json.Contains("Barrier") && loaded!.Points.All(p=>p.LeftBarrier==null && p.RightBarrier==null),
        "Earlier v1 circuits default to automatic protection without new keys");
    var changed=c.Copy();
    var wallHistory=new History();
    wallHistory.Push(changed);
    changed.Points[1]=changed.Points[1] with { LeftBarrier=BarrierMaterial.Open,RightBarrier=BarrierMaterial.Modular };
    Check(store.SaveSession(changed) && store.LoadSession()!.Points.SequenceEqual(changed.Points),
        "Explicit opening and absorber survive session reopen");
    var undone=wallHistory.Undo(changed);
    Check(undone.Points.SequenceEqual(c.Points) && wallHistory.Redo(undone).Points.SequenceEqual(changed.Points),
        "Independent barrier settings survive copy, undo and redo");

    var draft = new Circuit { Name = "" };
    var paint=c.Copy();
    paint.Pattern=KerbPattern.Grouped;
    paint.KerbAccent=0x40f0b4;
    paint.KerbEmblem=true;
    paint.Flag=CircuitFlag.Belgium;
    Check(store.SaveSession(paint) && store.LoadSession() is
        {Pattern:KerbPattern.Grouped,KerbAccent:0x40f0b4,KerbEmblem:true,Flag:CircuitFlag.Belgium} &&
        c.Pattern==KerbPattern.Classic && !c.KerbEmblem,"independent grouped paint round trip");
    Check(store.LoadSession()?.KerbMark==KerbMark.Slashes, "Legacy emblems retain paired slashes");
    paint.KerbMark=KerbMark.Bolt;
    paint.Flag=CircuitFlag.Wings;
    Check(store.SaveSession(paint) && store.LoadSession() is {KerbMark:KerbMark.Bolt,Flag:CircuitFlag.Wings},
        "Club flag and kerb symbol round trip");
    paint.KerbMark=(KerbMark)999;
    Check(!store.SaveSession(paint),"reject unknown kerb symbol");
    paint.KerbMark=KerbMark.Slashes;
    paint.KerbAccent=0x1000000;
    Check(!store.SaveSession(paint),"reject oversized accent");
    Check(store.SaveSession(draft) && store.LoadSession()?.Points.Count == 0, "Empty layout");
    draft.Points.Add(new(10, -5, 0));
    Check(store.SaveSession(draft) && store.LoadSession()?.Points.Count == 1, "Open layout");
    Check(store.Load(c.Name)?.Closed == true, "Session separate from library");
    c.Width = 22;
    store.Save(c);
    c.Width = 23;
    store.Save(c);
    Check(store.Load(c.Name)?.Width == 23 && store.ListNames().Length == 1, "Overwrite named layout");
    File.WriteAllText(path, "{");
    Check(store.Load(c.Name)?.Width == 22, "Recover previous save from backup");
    File.Delete(path + ".bak");
    var legacy = System.Text.Json.Nodes.JsonNode.Parse(json)!;
    var oldTrack = legacy["circuit"]!.AsObject();
    oldTrack.Remove("forest");
    foreach (var point in oldTrack["points"]!.AsArray()) point!.AsObject().Remove("elevation");
    File.WriteAllText(path, legacy.ToJsonString());
    Check(store.Load(c.Name) is { Forest: false } restored && restored.Points.All(k => k.Elevation == 0),
        "Earlier v1 documents use flat terrain with the original scenery");
    File.WriteAllText(path, json.Replace("\"version\": 1", "\"version\": 2"));
    Check(store.Load(c.Name) is null && store.ListNames().Length == 0, "Skip incompatible format");
    File.WriteAllText(path, json.Replace("\"both\"", "\"bad\""));
    Check(store.Load(c.Name) is null, "Reject unknown kerbs");
    File.WriteAllText(path, json.Replace("\"closed\": true,", ""));
    Check(store.Load(c.Name) is null, "Reject incomplete documents");
    File.WriteAllText(path, new string(' ', 1024 * 1024 + 1));
    Check(store.Load(c.Name) is null, "Reject oversized document");

    store.Save(c);
    c.Points[0] = new(float.NaN, 0, 0);
    ExpectSaveFailure(store, c);
    Check(!store.SaveSession(c) && store.LoadSession()?.Points.Count == 1, "Invalid autosave leaves previous session");
    Check(store.Load(c.Name)?.Width == 23, "Invalid explicit save leaves previous document");
    Check(!Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "No scratch files left");
    var blocked = new ProjectStore(path); // A file cannot contain a directory.
    blocked.Log("Read-only profile");
    Check(!blocked.SaveSession(draft) && blocked.LoadSession() is null, "Autosave handles inaccessible directory");
    ExpectSaveFailure(blocked, new Circuit());
    string log = Path.Combine(root, "tracklab.log");
    File.WriteAllText(log, new string('z', 256 * 1024));
    store.Log("one\ntwo");
    Check(File.Exists(log + ".1") && File.ReadAllLines(log).Single().EndsWith("one two"), "Bounded, single-line log");

    var history = new History();
    history.Push(draft);
    draft.Points.Clear();
    var old = history.Undo(draft);
    Check(old.Points.Count == 1 && history.CanRedo && !history.CanUndo, "Undo independent snapshot");
    draft.Points.Add(new(5, 4, 3));
    var next = history.Redo(old);
    Check(next.Points.Count == 0 && !history.CanRedo && history.CanUndo, "Redo independent snapshot");
    history.Push(history.Undo(next));
    Check(!history.CanRedo, "New edit discards redo");
    for (int i = 0; i < 140; ++i) history.Push(new Circuit { Name = i.ToString() });
    for (int i = 139; i >= 12; --i) Check(history.Undo(draft).Name == i.ToString(), "History order");
    Check(!history.CanUndo, "History capacity");
    history.Clear();
    Check(!history.CanUndo && !history.CanRedo && history.Undo(draft) == draft, "Clear");
    CircuitTransferChecks.Run(Path.Combine(root,"portable"));
    TestCopy(Path.Combine(root, "copies"));
    TestMissingPrimary(Path.Combine(root, "recovery"));
    TestGarage(Path.Combine(root, "paint"));
    TestDriverAppearance(Path.Combine(root, "driver"));
    TestRaceDesigns(Path.Combine(root, "presets"));
    TestRunLog(Path.Combine(root, "playtest"));
    TestReadableLog(Path.Combine(root, "report-profile"));
    TestBenchmarkReports(Path.Combine(root, "benchmark-profile"));
    TestRunFeed(Path.Combine(root, "feed"));
    MarkerReportChecks.Run(Path.Combine(root,"reports"));
    Console.WriteLine("Project storage, copying, recovery, logging, history, garage and playtest log tests passed.");
}
finally { temp.Delete(recursive: true); }

static void TestCopy(string profile)
{
    var store = new ProjectStore(profile);
    var examples = Examples.All();
    var reserved = examples.Select(c => c.Name).ToArray();
    var original = examples[4];
    var name = store.SuggestCopyName(original.Name, reserved);
    Check(name == original.Name + " copy" && store.SaveCopy(original, reserved[0], reserved) == null,
        "Suggest a new name and protect other examples");
    var first = store.SaveCopy(original, name, reserved) ?? throw new Exception("Copy example");
    Check(first.Name == name && first.Points.SequenceEqual(original.Points) &&
          !ReferenceEquals(first.Points, original.Points) && original.Name == reserved[4],
        "Copying preserves the example and its elevation while giving the new design its own knots");
    Check(store.SuggestCopyName(first.Name, reserved) == name + " 2" &&
        store.SuggestCopyName(original.Name, reserved) == name + " 2", "Number later copies");

    var path = Directory.GetFiles(Path.Combine(profile, "circuits"), "*.json").Single();
    var saved = File.ReadAllText(path);
    first.Forest = true;
    first.Width = 22;
    first.PitSide = -1;
    first.PitSegment = 2;
    first.AutoKerbs = false;
    first.Points[0] = first.Points[0] with { Kerb = KerbMode.Both, Elevation = 72.5f, Radius = 9.5f };
    Check(store.SaveCopy(first, " " + first.Name.ToUpperInvariant(), reserved) == null,
        "Refuse to replace the source");
    var custom = store.SaveCopy(first, " Café ", reserved) ?? throw new Exception("Copy unsaved edits");
    var reopened = new ProjectStore(profile);
    Check(custom.Name == "Café" && reopened.Load(custom.Name) is
        { Forest: true, Width: 22, PitSide: -1, PitSegment: 2, AutoKerbs: false } loaded &&
        loaded.Points.SequenceEqual(first.Points) && loaded.Closed == first.Closed && loaded.PitEnabled == first.PitEnabled,
        "Persist every edit, including pit and kerb settings");
    Check(store.SaveCopy(original, "cafe\u0301", reserved) == null && File.ReadAllText(path) == saved &&
        reopened.Load(name)!.Points.SequenceEqual(original.Points), "Protect normalized names and existing files");
    var draft = new Circuit { Name = "", Points = [new(4, 5, 6)] };
    Check(store.SaveCopy(draft, store.SuggestCopyName(draft.Name)) is { Name: "Untitled copy", Closed: false },
        "Copy an unnamed open draft");
    string longName = store.SuggestCopyName(new string('A', 56) + "🏁 Grand Prix");
    Check(longName.Length <= ProjectStore.EditorNameLimit && longName.Normalize().EndsWith(" copy"),
        "Trim a long title without splitting a surrogate pair");

    int successes = 0;
    Parallel.For(0, 8, _ =>
    {
        if (new ProjectStore(profile).SaveCopy(first, "Shared name") != null) Interlocked.Increment(ref successes);
    });
    Check(successes == 1 && reopened.Load("Shared name") != null &&
        !Directory.EnumerateFiles(profile, "*.tmp", SearchOption.AllDirectories).Any(),
        "Concurrent copy attempts create one document and leave no scratch files");
    File.WriteAllText(path, "{");
    Check(store.SaveCopy(original, name) == null && File.ReadAllText(path) == "{", "Protect unreadable files");
    File.Move(path, path + ".bak");
    Check(store.SaveCopy(original, name) == null && !File.Exists(path), "Protect orphaned backups");
}

static void TestMissingPrimary(string profile)
{
    var store = new ProjectStore(profile);
    var track = Examples.All()[0];
    track.Width = 14;
    store.Save(track);
    Check(store.SaveSession(track), "Save original working copy");
    track.Width = 18;
    store.Save(track);
    Check(store.SaveSession(track), "Replace working copy");
    var path = Directory.GetFiles(Path.Combine(profile, "circuits"), "*.json").Single();
    var session = Path.Combine(profile, "session.json");
    File.Delete(path);
    File.Delete(session);

    store = new ProjectStore(profile);
    Check(store.LoadSession()?.Width == 14, "Missing session falls back to the last backup");
    Check(store.ListNames().Length == 0 && store.Load(track.Name)?.Width == 14,
        "An orphaned named backup requires an explicit lookup");
    Check(!File.Exists(path) && !File.Exists(session) && store.ListNames().Length == 0,
        "Reading backups never reinstates deleted files or library entries");
    string log = File.ReadAllText(Path.Combine(profile, "tracklab.log"));
    Check(log.Contains("Recovered") && log.Contains("from backup"), "Log backup recovery");

    var other = new Circuit { Name = "Another layout" };
    Check(store.SaveSession(other), "Save a different session after recovery");
    File.Copy(session, path + ".bak", overwrite: true);
    Check(store.Load(track.Name) is null && store.ListNames().Length == 0,
        "Reject mismatched backup names when the primary is missing");
    File.Delete(session);
    File.WriteAllText(session + ".bak", "{");
    Check(store.LoadSession() is null, "Ignore a corrupt orphaned session backup");
    File.Delete(path + ".bak");
    File.Delete(session + ".bak");
    Check(store.Load(track.Name) is null && store.LoadSession() is null,
        "Removing both copies leaves the project deleted");
}

static void TestVenueLayouts(string path)
{
    var projects=new ProjectStore(path);
    var source=Examples.All().Single(c=>c.Name=="Briarfall Park");
    var originalLake=source.Props!.Single();
    source.Name="Café racing";
    projects.Save(source);
    var variant=ProjectStore.NewLayout(source);
    variant.Props=[new(PropKind.Hangar,123,246,15),new(PropKind.Tree,-200,-12,0),
        new(PropKind.Pond,80,40,45),new(PropKind.Lake,-215,-135,270)];
    variant.Width=22;
    variant.Points.RemoveAt(2);
    var shortTrack=projects.SaveCopy(variant,"Short")!;
    Check(source.VenueId==null && projects.Load(source.Name)!.Points.Count==shortTrack.Points.Count+1 &&
        projects.Load(source.Name)!.Width!=22, "No changes to original venue");
    Check(projects.SaveCopy(variant,"Short")==null,"Do not overwrite another route");
    var library=new ProjectStore(path);
    var sibling=library.Load("Short")!;
    Check(library.LayoutsAt(sibling).Select(c=>c.Name).SequenceEqual(["Café racing","Short"]) &&
        library.LayoutsAt(source).Length==2,"Bidirectional venue lookup after reopening");
    var maps=new ReferenceMaps(path);
    string venueKey=ProjectStore.VenueKey(source);
    var first=new ReferenceMap(0,0,.5f,-17,.45f);
    var adjusted=first.Calibrate(new(10,20),new(40,60),100);
    Check(adjusted.X==-10 && adjusted.Y==-20 && adjusted.MetresPerPixel==1,"Calibration fixes the first point");
    var secret="private reference image"u8.ToArray();
    maps.Save(venueKey,adjusted,secret);
    var local=maps.Read(ProjectStore.VenueKey(sibling));
    Check(local.Map==adjusted && local.Image.SequenceEqual(secret),"Share calibration only across this venue");
    Check(!maps.Exists(Heathrow.Id) && !new ReferenceMaps(Path.Combine(path,"other")).Exists(venueKey),"Profile isolation");
    try { maps.Save("../escape",first,secret); throw new Exception("Invalid map key accepted"); }
    catch(InvalidDataException) { }
    try { maps.Save(venueKey,first with {Rotation=float.NaN},secret); throw new Exception("NaN accepted"); }
    catch(InvalidDataException) { }
    foreach(byte[] bytes in new byte[][] { [],secret,[255,216,255,255,255,255],
        [137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,0,16,1,0,0,1,0] })
        try { ReferenceMaps.CheckDimensions(bytes); throw new Exception("Invalid map image header accepted"); }
        catch(InvalidDataException) { }
    maps.Forget(venueKey);
    Check(!maps.Exists(venueKey) && library.Load("Short")!=null,"Forget the map without touching the design");
    var independent=sibling.Copy();
    independent.Props!.Clear();
    Check(sibling.Props!.Count==4 && source.Props!.Single()==originalLake,"Props preserve undo isolation");
    var portable=Path.Combine(path,"Short.tracklab");
    ProjectStore.ExportCircuit(sibling,portable);
    Check(File.ReadAllText(portable).Contains("\"pond\"") && File.ReadAllText(portable).Contains("\"lake\""),
        "Water objects use portable enum names");
    var other=new ProjectStore(Path.Combine(path,"import"));
    var imported=other.SaveCopy(ProjectStore.PreviewImport(portable),"Touring")!;
    Check(imported.Props!.SequenceEqual(variant.Props!) && !File.ReadAllText(portable).Contains("private reference") &&
        !File.ReadAllText(portable).Contains("metresPerPixel"),"Only track objects travel in exports");
    Check(imported.VenueName==source.Name && other.LayoutsAt(source).Length==1,"Portable route grouping");
    var airport=Heathrow.Create();
    foreach(var c in airport) projects.Save(c);
    Check(library.LayoutsAt(airport[1]).Length==3 && library.LayoutsAt(sibling).Length==2,"Separate venues");
    Check(projects.SaveSession(airport[0]) && projects.LoadSession()?.VenueId==Heathrow.Id,"Restore airfield");
    var bad=airport[1].Copy();
    bad.VenueName=null;
    Check(!projects.SaveSession(bad),"Reject incomplete venue identity");
    bad.VenueName="Another venue";
    Check(!projects.SaveSession(bad),"Reject forged airfield name");
    File.WriteAllText(portable,File.ReadAllText(portable).Replace(sibling.VenueId!,"../other"));
    try { ProjectStore.PreviewImport(portable); throw new Exception("Invalid venue id accepted"); }
    catch(InvalidDataException) { }
    Console.WriteLine("Original, alternate, exported and imported circuit layouts passed.");
}

static void TestReadableLog(string profile)
{
    var directory = Path.Combine(profile, "Builds", "Logs");
    string path,raw;
    using (var log = new RunLog(profile, directory))
    {
        path = log.ReportPath ?? throw new Exception("Missing readable report");
        raw = log.FilePath!;
        Check(Path.GetDirectoryName(path) == directory, "Readable log beside local build");
        log.Write("startup", "TrackLab test");
        log.Write("session", "Highbank Oval · Formula · layout=hash");
        log.Write("lap", "Lap 2 · valid · 0:27.991");
        log.Write("impact", "Lap 2 S1 · Front right · Wall impact 26.9 m/s · normalMps=26.9 wheel=1");
        log.Write("briefing","Damage · FR TYRE · Severity 2/4 · Box for repairs");
        log.Write("heat","Coolant 118 °C · Cooling warning · Lift and coast back to the pits");
        log.Write("briefing","Pit repair · Restoring bodywork, tyres, suspension and cooling");
        log.Write("frame-time",new FrameTiming{Events=FrameEvent.GhostVisible,Total=608000,
            Process=4000,Ui=1000,Records=1250}.Describe());
        log.Write("warning", "Low tyre pressure");
        Check(SpinWait.SpinUntil(() =>
        {
            using var reader = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd().Contains("Low tyre pressure");
        }, 3000),
            "Report can be read during play");
        using var concurrent = new RunLog(profile, directory);
        Check(concurrent.ReportPath != null && concurrent.ReportPath != path, "Concurrent reports");
    }
    string text = File.ReadAllText(path);
    Check(text.Contains("Front right · Wall impact 26.9 m/s") && !text.Contains("normalMps=") &&
        text.Contains("Damage · FR TYRE") && text.Contains("Coolant 118 °C") && text.Contains("Pit repair") &&
        RunLog.ReadRecent(raw).Any(e=>e.Kind=="impact" && e.Message.Contains("normalMps=26.9 wheel=1")),
        "Readable impact, cooling and repair notes leave raw diagnostic fields intact");
    Check(text.Contains("after=GhostVisible") && text.Contains("betweenMs=603.00") &&
        text.Contains("recordQueueMs=1.25"),"Private report keeps frame timing details");
    Check(text.Contains("Highbank Oval") && !text.Contains("layout=hash") && text.Contains("0:27.991") &&
        text.Contains("Clean shutdown") && text.Contains("Warnings 1"), "Readable summary and shutdown");
    using var fallback = new RunLog(profile, path);
    Check(Path.GetDirectoryName(fallback.ReportPath) == Path.Combine(profile, "Logs", "Sessions"),
        "Unwritable build directory falls back to local profile");
    using var isolated = new RunLog(profile);
    Check(isolated.ReportPath == null && isolated.ArchiveReport(raw)==null, "Isolated profiles do not mirror reports");
    using var browser=new RunLog(profile,directory);
    Check(browser.ArchiveReport(raw)==path && browser.ArchiveReport(fallback.FilePath!)==fallback.ReportPath &&
        browser.ArchiveReport(isolated.FilePath!)==null,"F9 resolves the selected report beside a build or profile, with raw-only compatibility");
    string broken=Path.Combine(profile,"runs",$"tracklab-20090101T000000.0000000Z-{Guid.NewGuid():N}.jsonl");
    File.WriteAllText(broken,File.ReadLines(raw).First()+"\n{\"kind\":\"lap\"");
    string partial;
    using(var interrupted=ReadableRunLog.Open(profile,directory,broken)!)
    {
        partial=interrupted.FilePath;
        interrupted.Append(new(25,"startup","TrackLab test"));
        interrupted.Append(new(50,"driver","AI to manual"));
        interrupted.Append(new(75,"sector","S2 · 8.545 s"));
    }
    string unfinished=File.ReadAllText(partial);
    Check(browser.ArchiveReport(broken)==partial && RunLog.ReadRecent(broken).Length==1 &&
        unfinished.Contains("recording was interrupted") && !unfinished.Contains("Clean shutdown") &&
        unfinished.IndexOf("AI to manual",StringComparison.Ordinal)<unfinished.IndexOf("S2 · 8.545 s",StringComparison.Ordinal),
        "interrupted reports retain chronological events without a false shutdown");
    string unrelated=Path.Combine(directory,"tracklab-notes.txt");
    File.WriteAllText(unrelated,"keep");
    for(int i=0;i<22;i++) new RunLog(profile,directory).Dispose();
    Check(!File.Exists(partial) && File.ReadAllText(unrelated)=="keep" && File.Exists(browser.ReportPath) &&
        Directory.GetFiles(directory,"tracklab-*.txt").Length<=22,
        "bounded report rotation excludes unrelated files and concurrent writers");
}

static void TestBenchmarkReports(string profile)
{
    const string first="Fixture GPU A · Vendor A · Forward+ · Vulkan 1.3 · Windows 10.0.26100 · 1.2.3 · Rendering active · Windows reports no device problem";
    const string second="Fixture GPU B · Vendor B · Compatibility · OpenGL 4.6 · Windows 10.0.26100 · Version unavailable · Multiple matches · driver unconfirmed";
    (string Kind,string Message)[] rows=[
        ("benchmark-device",first), ("benchmark","fps=62.0 p95Ms=16.0 · Chase · Dry"),
        ("benchmark-device",second), ("benchmark","fps=44.0 p95Ms=27.0 · Chase · Rain"),
        ("benchmark-device",second), ("auto-tune","pass=1 quality=2 fps=52.00"),
        ("benchmark-device",first), ("tv-benchmark","t=10.0 fps=59.9 p95Ms=17.00")
    ];
    string raw,report;
    using(var log=new RunLog(profile,Path.Combine(profile,"Logs")))
    {
        raw=log.FilePath!;
        report=log.ReportPath!;
        log.Write("startup","TrackLab test");
        log.Write("marker","#1 · driver=AI");
        foreach(var row in rows) log.Write(row.Kind,row.Message);
    }
    var events=RunLog.ReadRecent(raw);
    Check(events.Skip(2).Take(rows.Length).Select(e=>(e.Kind,e.Message)).SequenceEqual(rows),
        "Saved JSONL pairs each benchmark with the adapter measured for that pass");
    var lines=File.ReadAllLines(report);
    int start=Array.FindIndex(lines,line=>line.Contains("benchmark-device"));
    Check(start>=0 && lines.Length>=start+rows.Length,"Private benchmark report present");
    foreach(var row in rows)
    {
        string line=lines[start++];
        Check(line.Contains($" {row.Kind} ") && line.EndsWith(row.Message,StringComparison.Ordinal),
            "Private text report retains each complete device snapshot and result in order");
    }
    Check(MarkerReport.Preview(raw,events,events[1]) is {} preview && !preview.Contains("Fixture GPU") &&
        !MarkerReport.Playtest(raw,events).Contains("Fixture GPU"),"Shared reports exclude private benchmark hardware");
}

static void TestRunLog(string profile)
{
    static string[] ReadLive(string file)
    {
        using var reader = new StreamReader(File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    using var log = new RunLog(profile);
    var path = log.FilePath ?? throw new Exception("Missing run log");
    string directory = Path.Combine(profile, "runs");
    Check(Path.GetDirectoryName(path) == directory && path.EndsWith(".jsonl"), "One JSON Lines file in runs");
    using (var other = new RunLog(profile))
        Check(other.FilePath != null && path != other.FilePath, "Separate simultaneous launches");

    log.Write("startup", $"Loaded {home}/sample\nsecond line");
    Parallel.For(0, 120, i => log.Write("event", $"event {i}"));
    log.Write(new string('k', 99), new string('x', 5000));
    // This is all that would be visible to a reader if the process stopped without Dispose.
    var incomplete = ReadLive(path);
    Check(incomplete.Length == 122, "Each event is flushed before exit");
    var seen = new HashSet<string>();
    long last = 0;
    foreach (string line in incomplete)
    {
        using var doc = JsonDocument.Parse(line);
        var entry = doc.RootElement;
        var ms = entry.GetProperty("ms").GetInt64();
        Check(entry.GetProperty("utc").GetDateTime().Kind == DateTimeKind.Utc && ms >= last, "Run clock and UTC");
        last = ms;
        string kind = entry.GetProperty("kind").GetString()!;
        string message = entry.GetProperty("message").GetString()!;
        Check(kind != "exit" && kind.Length <= 48 && message.Length <= 1024, "Unfinished run and length limits");
        if (kind == "startup" && home.Length > 1)
            Check(message == "Loaded ~/sample second line", "Redact home and normalize line breaks");
        if (kind == "event") seen.Add(message);
    }
    Check(seen.Count == 120, "Concurrent events remain independent JSON records");
    Check(log.Revision == 122 && log.Snapshot().SequenceEqual(RunLog.ReadRecent(path)),
        "Concurrent in-memory feed matches flushed records, including redaction");
    log.Dispose();
    log.Dispose();
    log.Write("ignored", "Late event after disposal");
    var complete = File.ReadAllLines(path);
    Check(complete.Length == incomplete.Length + 1 && complete.Take(incomplete.Length).SequenceEqual(incomplete),
        "Closing appends exactly one record");
    Check(log.Revision == 123 && log.Snapshot()[^1].Kind == "exit", "No late feed writes after disposal");
    using var exit = JsonDocument.Parse(complete[^1]);
    Check(exit.RootElement.GetProperty("kind").GetString() == "exit", "Clean shutdown marker");
    using var blocked = new RunLog(path);
    blocked.Write("startup", "No storage available");
    Check(blocked.FilePath is null, "Unavailable profiles do not prevent launch");
    Check(blocked.Revision == 1 && blocked.Snapshot().Single().Message == "No storage available" &&
        blocked.PreviousRuns().Length == 0, "In-memory events survive an unusable profile");

    var unrelated = new[] { "notes.jsonl", "tracklab-notes.jsonl", "tracklab-19990101T000000.0000000Z-not-a-guid.jsonl" };
    foreach (string name in unrelated) File.WriteAllText(Path.Combine(directory, name), "preserve");
    string oldest = Path.Combine(directory, $"tracklab-20000101T000000.0000000Z-{Guid.NewGuid():N}.jsonl");
    File.WriteAllText(oldest, "{}\n");
    for (int i = 0; i < 21; i++) new RunLog(profile).Dispose();
    Check(!File.Exists(oldest) && Directory.GetFiles(directory).Length == 20 + unrelated.Length,
        "Retention keeps twenty recent runs including incomplete ones");
    Check(unrelated.All(name => File.ReadAllText(Path.Combine(directory, name)) == "preserve"),
        "Retention leaves unrelated JSON Lines files intact");

    using var large = new RunLog(profile);
    string manyBytes = new string('界', 1024);
    for (int i = 0; i < 750; i++) large.Write("sample", manyBytes);
    long ordinary = new FileInfo(large.FilePath!).Length;
    Check(large.Revision == 750 && large.Snapshot().Length == 500,
        "A capped on-disk log keeps accepting live events");
    const int cap = 4 * 1024 * 1024;
    Check(ordinary > cap - 144 * 1024 && ordinary <= cap - 127 * 1024, "Ordinary events respect the reserve");
    Check(large.TryMark("Late F8") && RunLog.ReadRecent(large.FilePath!).Count(e=>e.Kind=="warning")==1,
        "A capped log warns once and keeps late bookmarks");
    large.Write("error", "Storage failure");
    for (int i = 0; i < 20; i++) large.Write("fatal", manyBytes);
    large.Dispose();
    Check(new FileInfo(large.FilePath!).Length <= cap, "All records including errors respect the byte cap");
    var lines = File.ReadAllLines(large.FilePath!);
    Check(lines.Any(x => x.Contains("Late F8")) && lines.Any(x => x.Contains("Storage failure")) && lines[^1].Contains("\"kind\":\"exit\""),
        "Errors and clean exit survive a full log");
}

static void TestRunFeed(string profile)
{
    using var log = new RunLog(profile);
    Check(log.Revision == 0 && log.Snapshot().Length == 0 && log.PreviousRuns().Length == 0, "Empty feed");
    string path = log.FilePath ?? throw new Exception("Missing run log");
    for (int i = 0; i < 605; ++i) log.Write("sample", $"sample {i}");
    var events = log.Snapshot();
    Check(events.Length == 500 && events[0].Message == "sample 105" && events[^1].Message == "sample 604",
        "Ring retains the latest 500 in chronological order");
    Check(events.SequenceEqual(RunLog.ReadRecent(path)), "Disk history reads the same tail");
    events[0] = default;
    Check(log.Snapshot()[0].Message == "sample 105" && log.Revision == 605, "Snapshot isolates mutations");
    log.Dispose();

    string directory = Path.GetDirectoryName(path)!;
    string Historical(string year) => Path.Combine(directory, $"tracklab-{year}0101T000000.0000000Z-{Guid.NewGuid():N}.jsonl");
    var first = Historical("2000");
    var second = Historical("2001");
    var big = Historical("2002");
    using (var file = File.Create(big)) file.SetLength(4 * 1024 * 1024 + 1);
    string sample = File.ReadLines(path).First();
    File.WriteAllText(second, sample + "\n" + new string('{', 11000) + "\n" +
        new string('x', 64) + "\n" + sample.Replace("sample 0", "after corruption") + "\n{\"ms\":");
    File.WriteAllText(first, sample); // Deliberately modified more recently than the second launch.
    string unrelated = Path.Combine(directory, "notes.jsonl");
    File.WriteAllText(unrelated, sample);
    Check(log.PreviousRuns().SequenceEqual(new[] { second, first }), "Prior launches ordered by filename only");
    Check(RunLog.ReadRecent(second).Select(x => x.Message).SequenceEqual(new[] { "sample 0", "after corruption" }),
        "Ignore oversized, malformed and unfinished lines without hiding good records");
    Check(RunLog.ReadRecent(first).Length == 1, "Complete record without final newline");
    Check(RunLog.ReadRecent(unrelated).Length == 0 && RunLog.ReadRecent(big).Length == 0 &&
        RunLog.ReadRecent(Historical("1999")).Length == 0, "Ignore unrelated, oversized or missing files");
}

static void TestRaceDesigns(string directory)
{
    var all=RaceDesigns.All;
    int last=all.Length-1, lastSponsor=Garage.SponsorCount-1;
    Check(all.Length>=216 && all.Length==RaceDesigns.Count && all.All(d=>d.Name.Length is >0 and <=14) &&
        all.Select(d=>d.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==all.Length &&
        all.Select(d=>(d.Main,d.Second,d.Accent)).Distinct().Count()==all.Length &&
        all.Chunk(RaceDesigns.GroupSize).All(page=>page.Length==9 && page.Select(d=>d.Group).Distinct().Count()==1) &&
        all.Select(d=>d.Group).Distinct().Count()==all.Length/RaceDesigns.GroupSize,
        "Full pages of nine distinct preset paints with compact names");
    Check(all[53].Name=="Strobe" && all[54].Name=="Spotify" && all[55].Name=="Silver Arrows" &&
        all[56].Name=="Black Arrows" && RaceDesigns.ForSponsor(54)==54 && RaceDesigns.ForSponsor(55)==56,
        "Stable IDs at the original catalogue boundary");
    Check(all.All(d=>d.Scheme is >=0 and <=18 and not Garage.Comet) &&
        all.GroupBy(d=>d.Scheme).Count()==18, "Designs use every non-Comet scheme");

    var garage=new Garage(directory);
    string Body(int car,int model,int id,int channel) => $"b{((car*3+model)*all.Length+id)*3+channel:x5}";
    string Helmet(int car,int id,int channel) => $"d{(car*all.Length+id)*3+channel:x5}";
    for (int car=0;car<Garage.Cars;car++)
    {
        Check(garage.Number(car)==7 && garage.Design(car)==-1 && garage.HelmetDesign(car)==-1 &&
            garage.Scheme(car)==0 && garage.HelmetScheme(car)==0,"Defaults retain manual paint");
        garage.SetNumber(car,car switch {0=>0,1=>7,2=>99,3=>81,_=>23});
        for (int slot=0;slot<3;slot++)
        {
            Check(garage.Sponsor(car,slot)==-1 && garage.Sponsor(car,slot,true)==-1,"Empty sponsor slots");
            garage.SetSponsor(car,slot,car*3+slot);
            garage.SetSponsor(car,slot,lastSponsor-car*3-slot,true);
        }
        garage.SelectPattern(car,Garage.PatternCount(car)-1);
        garage.Paint(car,0,"eeaaff");
        garage.PaintHelmet(car,1,"deffed");
        for(int model=0;model<Garage.ModelCount(car);model++)
        {
            garage.SelectVariant(car,model);
            for(int i=0;i<all.Length;i++)
            {
                var design=all[i];
                garage.SelectDesign(car,i);
                garage.SelectHelmetDesign(car,i);
                Check(garage.Scheme(car)==design.Scheme && garage.HelmetScheme(car)==design.Scheme,
                    "Body and helmet load the selected motif");
                string[] palette=[design.Main,design.Second,design.Accent];
                Check(palette.Distinct().Count()==3 && palette.All(c=>c.Length==6 && c.All(char.IsAsciiHexDigit)),
                    "Three valid channels per preset");
                for(int ch=0;ch<3;ch++)
                {
                    Check(garage.Colour(car,ch)==palette[ch],"New body combination has its own paint");
                    if (model==0)
                    {
                        Check(garage.HelmetColour(car,ch)==palette[ch],"Independent helmet palette");
                        garage.PaintHelmet(car,ch,Helmet(car,i,ch).ToUpperInvariant());
                    }
                    garage.Paint(car,ch,Body(car,model,i,ch).ToUpperInvariant());
                }
            }
        }
    }
    garage.SelectHelmetDesign(0,0);
    Check(garage.Save(),"Save a fully painted catalogue");
    string path=Path.Combine(directory,"garage.json");
    Check(new FileInfo(path).Length>65536,"Full catalogue exceeds the previous profile budget");
    garage=new Garage(directory);
    Check(garage.Design(0)==last && garage.HelmetDesign(0)==0 && garage.Number(0)==0 &&
        garage.Number(1)==7 && garage.Number(2)==99 && garage.Number(3)==81 && garage.Number(4)==23,
        "Class-specific helmet, design and number persist");
    for(int car=0;car<Garage.Cars;car++)
    {
        for(int slot=0;slot<3;slot++)
            Check(garage.Sponsor(car,slot)==car*3+slot && garage.Sponsor(car,slot,true)==lastSponsor-car*3-slot,
                "All six sponsor slots persist independently");
        for(int model=0;model<Garage.ModelCount(car);model++)
        {
            garage.SelectVariant(car,model);
            for(int i=0;i<all.Length;i++)
            {
                garage.SelectDesign(car,i);
                garage.SelectHelmetDesign(car,i);
                for(int ch=0;ch<3;ch++)
                    Check(garage.Colour(car,ch)==Body(car,model,i,ch) &&
                        garage.HelmetColour(car,ch)==Helmet(car,i,ch),
                        "Preset body paint follows model while helmet follows class");
            }
        }
    }
    garage.PaintHelmet(1,2,"#bada55");
    garage.Reset(1);
    Check(garage.Colour(1,2)==all[last].Accent && garage.HelmetColour(1,2)==Helmet(1,last,2) &&
        garage.Colour(1,0,Garage.Comet,0)=="eeaaff","Body reset leaves helmet and GT Comet alone");
    garage.ResetHelmet(1);
    Check(garage.HelmetColour(1,0)==all[last].Main,"Helmet reset uses its own design");
    garage.SelectVariant(1,0);
    garage.SelectDesign(1,-1);
    garage.SelectHelmetDesign(1,-1);
    Check(garage.Scheme(1)==Garage.Comet && garage.Colour(1,0)=="eeaaff" &&
        garage.HelmetColour(1,1)=="deffed","Return to manual paint without losing colours");
    garage.SelectDesign(1,8);
    garage.SelectPattern(1,2);
    garage.SetSponsor(1,0,-1);
    Check(garage.Design(1)==-1 && garage.Scheme(1)==2 && garage.Sponsor(1,0)==-1 &&
        garage.Sponsor(1,0,true)==lastSponsor-3,"Manual pattern and sponsor removal");

    var data=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
    data["Designs"]![1]=RaceDesigns.Count;
    data["Helmets"]![0]=-9;
    data["Numbers"]![2]=100;
    data["Sponsors"]![0]=Garage.SponsorCount;
    data["HelmetPaint"]=null;
    File.WriteAllText(path,data.ToJsonString());
    garage=new Garage(directory);
    Check(garage.Design(1)==-1 && garage.HelmetDesign(0)==-1 && garage.Number(2)==7 &&
        garage.Sponsor(0,0)==-1 && garage.Sponsor(0,1)==1 && garage.Colour(0,2)==Body(0,2,last,2) &&
        garage.HelmetColour(1,1)==all[last].Second,"Corrupt selections do not discard valid paints");

    TestSponsorColours(Path.Combine(directory,"sponsors"));
    TestDesignMigration(directory);
    TestCupMigration(directory);
    Console.WriteLine($"All {all.Length} designs, {Garage.SponsorCount} sponsors, numbers and paint migration passed.");
}

static void TestSponsorColours(string directory)
{
    var garage=new Garage(directory);
    Check(Garage.SponsorCount>=154 && RaceDesigns.ForSponsor(-1)==-1 &&
        RaceDesigns.ForSponsor(Garage.SponsorCount)==-1 && !garage.UseSponsorColours(0),
        "Missing main sponsors have no colour action");
    garage.SetNumber(0,28);
    garage.SetSponsor(0,1,7);
    garage.SetSponsor(0,2,53);
    garage.SetSponsor(0,1,15,true);
    garage.SetSponsor(0,2,11,true);
    for(int id=0;id<Garage.SponsorCount;id++)
    {
        int design=RaceDesigns.ForSponsor(id);
        var target=RaceDesigns.All[design];
        Check(target.Sponsor==id,"One palette per sponsor in stable sponsor order");
        int body=garage.Design(0), helmet=garage.HelmetDesign(0);
        garage.SetSponsor(0,0,id);
        Check(garage.Design(0)==body && garage.UseSponsorColours(0) && garage.Design(0)==design &&
            garage.HelmetDesign(0)==helmet && garage.Colour(0,0)==target.Main,
            "Sponsor colours are explicit and leave the helmet intact");
        int other=Garage.SponsorCount-1-id;
        garage.SetSponsor(0,0,other,true);
        Check(garage.HelmetDesign(0)==helmet && garage.UseSponsorColours(0,true) &&
            garage.HelmetDesign(0)==RaceDesigns.ForSponsor(other) && garage.Design(0)==design &&
            garage.Number(0)==28 && garage.Sponsor(0,0)==id && garage.Sponsor(0,0,true)==other &&
            garage.Sponsor(0,1)==7 && garage.Sponsor(0,2)==53 &&
            garage.Sponsor(0,1,true)==15 && garage.Sponsor(0,2,true)==11,
            "Helmet sponsor palette preserves the number, car and secondary decals");
    }
    garage.Paint(0,1,"fada00");
    garage.SelectDesign(0,0);
    Check(garage.UseSponsorColours(0) && garage.Colour(0,1)=="fada00","Return to custom sponsor colours");
    garage.SetSponsor(0,0,-1);
    Check(!garage.UseSponsorColours(0) && garage.Colour(0,1)=="fada00","Removing a decal preserves the paint");
}

static void TestDesignMigration(string directory)
{
    const int old=54;
    var body=new string?[9*old*3];
    var helmet=new string?[3*(old+1)*3];
    for(int row=0;row<9;row++) body[((row+1)*old-1)*3+2]=$"cafe0{row}";
    for(int car=0;car<3;car++)
    {
        helmet[car*(old+1)*3]=$"face0{car}";
        helmet[(car*(old+1)+old)*3+1]=$"beef0{car}";
    }
    File.WriteAllText(Path.Combine(directory,"garage.json"),JsonSerializer.Serialize(new
    {
        Version=2, Variants=new int[3], Patterns=new int[3], Paint=new string?[3*3*9*3],
        Designs=new[]{53,53,53}, Helmets=new[]{53,53,53}, DesignPaint=body, HelmetPaint=helmet
    }));
    var garage=new Garage(directory);
    for(int car=0;car<3;car++)
    {
        Check(garage.HelmetColour(car,1)==$"beef0{car}","Preserve old helmet row");
        garage.SelectHelmetDesign(car,-1);
        Check(garage.HelmetColour(car,0)==$"face0{car}","Preserve manual helmet row");
        for(int model=0;model<3;model++)
        {
            garage.SelectVariant(car,model);
            Check(garage.Colour(car,2)==$"cafe0{3*car+model}","Preserve old model row");
            garage.SelectDesign(car,54);
            Check(garage.Colour(car,2)==RaceDesigns.All[54].Accent,"New palette starts clean");
            garage.SelectDesign(car,53);
        }
    }
    Check(garage.Save() && new Garage(directory).Colour(2,2)=="cafe08","Persist migrated catalogue width");
}

static void TestCupMigration(string directory)
{
    string path=Path.Combine(directory,"garage.json");
    const int count=216;
    var paint=Enumerable.Range(0,9*count*3).Select(i=>i.ToString("x6")).ToArray();
    var helmets=Enumerable.Range(0,3*(count+1)*3).Select(i=>(i+10000).ToString("x6")).ToArray();
    File.WriteAllText(path,JsonSerializer.Serialize(new
    {
        Version=2, Variants=new[]{1,2,0}, Patterns=new[]{0,9,8}, Paint=new string?[3*3*9*3],
        Designs=new[]{53,55,215}, Helmets=new[]{215,10,0}, Numbers=new[]{99,0,9},
        Sponsors=Enumerable.Range(0,18).Select(i=>i+100).ToArray(),
        DesignCount=count, DesignPaint=paint, HelmetPaint=helmets
    }));
    var garage=new Garage(directory);
    Check(garage.Number(0)==99 && garage.Number(1)==0 && garage.Number(2)==9 && garage.Pattern(1)==9 &&
        garage.Design(2)==215 && garage.HelmetDesign(0)==215,"Retain three-class selections");
    for(int car=3;car<Garage.Cars;car++)
    {
        Check(garage.Number(car)==7 && garage.Design(car)==-1 && garage.HelmetDesign(car)==-1 &&
            garage.Variant(car)==0 && garage.Pattern(car)==0 && garage.Sponsor(car,0)==-1 &&
            garage.Sponsor(car,2,true)==-1,"Cup cars start with separate defaults");
        garage.SetSponsor(car,0,car+50);
        garage.UseSponsorColours(car);
        garage.Paint(car,0,$"bad00{car}");
    }
    Check(garage.Save(),"Expand three classes to five");
    garage=new Garage(directory);
    for(int car=0;car<3;car++)
    {
        for(int slot=0;slot<3;slot++)
            Check(garage.Sponsor(car,slot)==100+car*6+slot && garage.Sponsor(car,slot,true)==103+car*6+slot,
                "Existing decals stay with their class");
        for(int model=0;model<3;model++)
        {
            garage.SelectVariant(car,model);
            for(int id=0;id<count;id++)
            {
                garage.SelectDesign(car,id);
                garage.SelectHelmetDesign(car,id);
                for(int channel=0;channel<3;channel++)
                    Check(garage.Colour(car,channel)==paint[((car*3+model)*count+id)*3+channel] &&
                        garage.HelmetColour(car,channel)==helmets[(car*(count+1)+id+1)*3+channel],
                        "Existing 216-design rows survive a five-class save");
            }
        }
    }
    static void Reject(Action action)
    {
        try { action(); }
        catch(ArgumentOutOfRangeException) { return; }
        throw new Exception("Invalid garage index accepted");
    }
    Reject(()=>garage.SelectVariant(3,1));
    Reject(()=>garage.Colour(4,1,0,0));
    Reject(()=>garage.SelectPattern(4,Garage.Comet));
    Reject(()=>garage.SetNumber(-1,4));
    Reject(()=>garage.SelectDesign(int.MaxValue,0));
    var data=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
    data["Variants"]![3]=1;
    data["Variants"]![4]=int.MinValue;
    data["Patterns"]![3]=Garage.Comet;
    File.WriteAllText(path,data.ToJsonString());
    garage=new Garage(directory);
    Check(garage.Variant(3)==0 && garage.Variant(4)==0 && garage.Pattern(3)==0 &&
        garage.Colour(3,0)=="bad003" && garage.Colour(4,0)=="bad004",
        "Reject corrupt cup variants without changing valid colours");
    data["DesignCount"]=int.MaxValue;
    File.WriteAllText(path,data.ToJsonString());
    garage=new Garage(directory);
    Check(garage.Design(4)==-1 && garage.HelmetDesign(2)==-1 && garage.Number(0)==99,
        "Untrusted catalogue widths never determine allocation size or invalidate unrelated fields");
}

static void TestDriverAppearance(string directory)
{
    var garage=new Garage(directory);
    garage.SelectHelmetDesign(0,5);
    garage.PaintHelmet(0,1,"f1c277");
    Check(garage.Driver==null && garage.Save(),"No implicit driver on a legacy garage");
    string file=Path.Combine(directory,"garage.json");
    var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
    json.Remove("Driver");
    json.Remove("Crew");
    File.WriteAllText(file,json.ToJsonString());
    garage=new Garage(directory);
    Check(garage.Driver==null && garage.HelmetDesign(0)==5,"Missing identity preserves helmet");
    var chosen=new DriverLook{Female=true,Build=2,Chest=0,Height=0,Hair=4,Face=2,Suit=2,
        Skin="734623",Eyes="6b7b74",HairColour="343425",Primary="100f1f",Secondary="b02034",Accent="55eedd"};
    Check(garage.SaveDriver(chosen),"Save driver");
    garage=new Garage(directory);
    Check(garage.Driver==chosen && garage.HelmetColour(0,1)=="f1c277","Driver roundtrip and helmet separation");
    var roster=Enumerable.Range(0,CrewLook.Count).Select(CrewLook.Default).ToArray();
    Check(roster.SequenceEqual(Enumerable.Range(0,CrewLook.Count).Select(garage.Crew)),"Legacy crew defaults");
    var fitted=roster[13] with{Height=163,Chest=2,Cut=1,Skin="534332"};
    roster[13]=fitted;
    Check(!garage.SaveCrew(roster[..13]) && garage.SaveCrew(roster),"Only save complete rosters");
    roster[13]=CrewLook.Default(13);
    Check(garage.Crew(13)==fitted,"Editing a roster preserves the saved selection");
    garage=new Garage(directory);
    Check(garage.Crew(13)==fitted && garage.Crew(12)==roster[12] && garage.Driver==chosen,"Individual crew roundtrip");
    json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
    garage.SelectVoices(2,0);
    garage.SelectVoices(1,5);
    var team=Enumerable.Range(0,CrewLook.Count).Select(garage.Crew).ToArray();
    team[CrewLook.Engineer]=team[CrewLook.Engineer] with{Height=187};
    team[CrewLook.Analyst]=team[CrewLook.Analyst] with{Cut=0};
    Check(garage.Driver==null && garage.SaveDriver(Garage.DefaultDriver(1)) && garage.SaveCrew(team),
        "Save a second pair of voices");
    garage=new Garage(directory);
    garage.SelectVoices(1,5);
    Check(garage.Driver==Garage.DefaultDriver(1) && garage.Crew(CrewLook.Engineer)==team[CrewLook.Engineer],
        "Voice edits survive a restart");
    garage.SelectVoices(2,0);
    Check(garage.Driver==chosen && garage.Crew(CrewLook.Engineer)==roster[CrewLook.Engineer] &&
        garage.Crew(CrewLook.Analyst)==team[CrewLook.Analyst] && garage.Crew(13)==fitted,
        "Legacy portraits belong to their first voices and the rest of the crew is shared");
    var legacyCrew=json["Crew"]!.AsArray();
    while(legacyCrew.Count>14) legacyCrew.RemoveAt(14);
    File.WriteAllText(file,json.ToJsonString());
    var upgraded=new Garage(directory);
    Check(upgraded.Crew(13)==fitted && upgraded.Crew(CrewLook.Engineer)==CrewLook.Default(CrewLook.Engineer) &&
        upgraded.Crew(CrewLook.Analyst)==CrewLook.Default(CrewLook.Analyst),"0.5 crew survives adding garage staff");
    upgraded.SelectVoices(2,0);
    Check(upgraded.Driver==chosen && upgraded.Crew(CrewLook.Engineer)==Garage.DefaultEngineer(0),
        "A 14-member roster has no legacy engineer to bind");
    json["Crew"]![0]=null;
    json["Crew"]![13]!["Height"]=190;
    json["Crew"]![13]!["HairColour"]=null;
    json["Crew"]![13]!["Chest"]=-1;
    json["Driver"]!["Height"]=-1;
    json["Driver"]!["Hair"]=5;
    json["Driver"]!["Face"]=-1;
    json["Driver"]!["Primary"]="invalid";
    json["Driver"]!["Skin"]=null;
    File.WriteAllText(file,json.ToJsonString());
    var defaults=new DriverLook();
    var clean=new Garage(directory);
    Check(clean.Crew(0)==roster[0] && clean.Crew(13)==(fitted with{Height=roster[13].Height,Chest=roster[13].Chest}),
        "Invalid crew fields reset individually");
    Check(clean.Driver==(chosen with{Height=defaults.Height,Hair=defaults.Hair,Face=defaults.Face,
        Skin=defaults.Skin,Primary=defaults.Primary}) && clean.HelmetDesign(0)==5,
        "Invalid fields reset individually");
    // Block the temporary profile's rename target with a directory.
    File.Delete(file);
    Directory.CreateDirectory(file);
    Check(!garage.SaveCrew(roster) && garage.Crew(13)==fitted,"Failed save leaves the chosen crew in memory");
    Check(!garage.SaveDriver(defaults) && garage.Driver==chosen,"Failed save leaves the chosen identity in memory");
    Console.WriteLine("Driver appearance migration, roundtrip, field validation and rollback passed.");
}

static void TestGarage(string directory)
{
    var garage = new Garage(directory);
    Check(Enumerable.Range(0,Garage.Cars).Select(Garage.ModelCount).SequenceEqual([3,3,3,1,1,10,1,1]),
        "Stable model counts including ten monster trucks and one stadium truck");
    Check(Enumerable.Range(0,Garage.Cars).Select(Garage.PatternCount).SequenceEqual([9,10,9,9,9,9,9,9]),
        "Only GT models gain the tenth livery");
    var defaults = new string[Garage.Cars, Garage.PatternCount(1), 3];
    var palettes = new HashSet<string>();
    for (int car = 0; car < Garage.Cars; car++)
    {
        Check(garage.Variant(car) == 0 && garage.Pattern(car) == 0, "Default model and pattern");
        for (int pattern = 0; pattern < Garage.PatternCount(car); pattern++)
        {
            garage.SelectPattern(car, pattern);
            var colours = Enumerable.Range(0, 3).Select(ch => garage.Colour(car, ch)).ToArray();
            Check(colours.Distinct().Count() == 3 && palettes.Add(string.Concat(colours)), "Distinct default palettes");
            for (int channel = 0; channel < 3; channel++)
            {
                string rgb = colours[channel];
                Check(rgb.Length == 6 && rgb.All(char.IsAsciiHexDigit) && rgb == rgb.ToLowerInvariant(), "RGB hex format");
                defaults[car, pattern, channel] = rgb;
            }
        }
    }

    var untouched = new Garage(directory);
    Check(Enumerable.Range(0,Garage.ModelCount(5)).Select(model=>untouched.Colour(5,model,0,0)).Distinct().Count()==10,
        "Each monster truck has a distinct factory paint");
    static string Custom(int car, int model, int pattern, int channel) => $"ab{car}{model}{pattern}{channel}";
    for (int car = 0; car < Garage.Cars; car++)
    {
        for (int model = 0; model < Garage.ModelCount(car); model++)
        for (int pattern = 0; pattern < Garage.PatternCount(car); pattern++)
        {
            garage.SelectVariant(car, model);
            garage.SelectPattern(car, pattern);
            for (int channel = 0; channel < 3; channel++)
            {
                Check(garage.Colour(car, channel) == untouched.Colour(car,model,pattern,channel), "New combination starts untouched");
                garage.Paint(car, channel, Custom(car, model, pattern, channel).ToUpperInvariant());
            }
        }
        garage.SelectVariant(car, car%Garage.ModelCount(car));
        garage.SelectPattern(car, (car + 2) % Garage.PatternCount(car));
    }
    Check(garage.Save(), "Save into a new profile");
    garage = new Garage(directory);
    for (int car = 0; car < Garage.Cars; car++)
        Check(garage.Variant(car) == car%Garage.ModelCount(car) && garage.Pattern(car) == (car + 2) % Garage.PatternCount(car), "Last choice per class");
    garage.Reset(1);
    garage.Paint(2, 0, "#ffeedd");
    garage.Paint(2, 0, "hello!");
    Check(garage.Save(), "Overwrite garage");
    garage = new Garage(directory);
    for (int car = 0; car < Garage.Cars; car++)
    for (int model = 0; model < Garage.ModelCount(car); model++)
    for (int pattern = 0; pattern < Garage.PatternCount(car); pattern++)
    {
        garage.SelectVariant(car, model);
        garage.SelectPattern(car, pattern);
        for (int channel = 0; channel < 3; channel++)
        {
            var expected = (car, model, pattern) == (1, 1, 3)
                ? defaults[car, pattern, channel] : Custom(car, model, pattern, channel);
            Check(garage.Colour(car, channel) == expected, "Independent liveries and scoped reset");
        }
    }
    var path = Path.Combine(directory, "garage.json");
    Check(!new Garage(path).Save(), "Inaccessible garage directory");
    var data = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
    data["Variants"]![0] = -1;
    data["Patterns"]![0] = Garage.Patterns;
    data["Paint"]![0] = "zzzzzz";
    File.WriteAllText(path, data.ToJsonString());
    garage = new Garage(directory);
    Check(garage.Colour(0, 0) == defaults[0, 0, 0] && garage.Colour(0, 1) == Custom(0, 0, 0, 1),
        "Invalid fields leave valid choices intact");

    // Load a garage saved before Comet, paint it on the Volante and make
    // sure none of the 243 existing paint slots shifted or were replaced.
    var nine = Enumerable.Range(0, 3 * 3 * 9 * 3).Select(i => i.ToString("x6")).ToArray();
    File.WriteAllText(path, JsonSerializer.Serialize(new
    {
        Version = 2, Variants = new[] { 2, 1, 0 }, Patterns = new[] { 8, 7, 6 }, Paint = nine
    }));
    garage = new Garage(directory);
    Check(garage.Variant(1)==1 && garage.Pattern(1)==7 && garage.Colour(1,1,Garage.Comet,0)=="e4ff24",
        "Existing GT selection and new Comet colours");
    garage.SelectPattern(1,Garage.Comet);
    garage.Paint(1,1,"badabc");
    Check(garage.Save(),"Save Comet");
    garage = new Garage(directory);
    Check(garage.Pattern(0)==8 && garage.Pattern(1)==Garage.Comet && garage.Pattern(2)==6 &&
          garage.Colour(1,1)=="badabc","Preserve class selections and Comet paint");
    garage.Reset(1);
    Check(garage.Colour(1,1)==defaults[1,Garage.Comet,1],"Reset only Comet");
    for (int car=0; car<3; car++)
    for (int model=0; model<3; model++)
    for (int pattern=0; pattern<9; pattern++)
    for (int channel=0; channel<3; channel++)
        Check(garage.Colour(car,model,pattern,channel)==nine[((car*3+model)*9+pattern)*3+channel],
            "Preserve all nine earlier patterns");

    var oldPaint = Enumerable.Range(0, 3 * 3 * 6 * 3).Select(i => i.ToString("x6")).ToArray();
    File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
    {
        Version = 1, Variants = new[] { 0, 1, 2 }, Patterns = new[] { 3, 4, 5 }, Paint = oldPaint
    }));
    garage = new Garage(directory);
    for (int car = 0; car < 3; car++)
    for (int model = 0; model < 3; model++)
    for (int pattern = 0; pattern < 6; pattern++)
    for (int channel = 0; channel < 3; channel++)
        Check(garage.Colour(car, model, pattern, channel) == oldPaint[((car * 3 + model) * 6 + pattern) * 3 + channel],
            "Preserve every legacy paint slot");
    garage.SelectPattern(2, 8);
    Check(garage.Colour(2, 1) == defaults[2, 8, 1], "New patterns start with their own palette");
    garage.Paint(2, 1, "bada55");
    Check(garage.Save(), "Save expanded palette");
    garage = new Garage(directory);
    Check(garage.Pattern(0) == 3 && garage.Pattern(2) == 8 && garage.Colour(2, 1) == "bada55" &&
        garage.Colour(2, 2, 5, 2) == oldPaint[^1], "New and old paint survive a reload");
    foreach (string damaged in new[] { "{", "null", """{"Version":1,"Variants":[]}""", new string('x', 20_000) })
    {
        File.WriteAllText(path, damaged);
        Check(new Garage(directory).Colour(0, 0) == defaults[0, 0, 0], "Unreadable garage falls back to original paint");
    }
}

static void ExpectSaveFailure(ProjectStore store, Circuit c)
{
    try { store.Save(c); }
    catch (IOException) { return; }
    throw new Exception("Save must throw IOException");
}

static void Check(bool success, string scenario)
{
    if (!success) throw new Exception(scenario);
}
