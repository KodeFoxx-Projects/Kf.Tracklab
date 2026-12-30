using System.Text.Json;
using TrackLab;

internal static class MarkerReportChecks
{
    public static void Run(string root)
    {
        static void Check(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException("Marker reports · "+reason);
        }
        const string startup="Development 0.2 (0.2-20261215.233423) · private OS name";
        const string plan="Private Circuit · GT · model 1 · livery 3 · Qualifying · AI · 1000 m";
        var marker=new LogEntry(30_000,"marker",
            "#19 · driver=AI phase=PUSH lap=2 S1 km/h=155 gear=4 tyreC=79 wear=4% camera=Director order=Push private");
        LogEntry[] events=[
            new(0,"startup",startup),
            new(5,"session",plan),
            new(9_999,"error","Private"),
            new(10_000,"sample","fps=55.8 maxFrameMs=59 framesOver50ms=1 · Private"),
            new(12_000,"stall","Frame 199 ms · /Users/Private/etc"),
            new(15_000,"stall","Frame 999999999999999999999 ms"),
            new(16_000,"sample","fps=NaN maxFrameMs=9999 framesOver50ms=7 · Private"),
            new(21_000,"warning","Godot Warning shader Private"),
            marker,
            new(33_000,"sample","fps=63.6 maxFrameMs=43 framesOver50ms=0 · Private"),
            new(35_000,"error",@"Managed System.InvalidOperationException C:\Users\Private"),
            new(35_001,"error","Godot Error outside window"),
            new(35_002,"exit","")
        ];
        string report=MarkerReport.Preview(null,events,marker)??"";
        foreach(var (token,display) in new[]{("ClioCup","Clio Cup"),("M2CS","M2 CS"),("Clio Cup","Clio Cup"),("M2 CS","M2 CS"),("FunCup","Fun Cup"),("Fun Cup","Fun Cup")})
        {
            LogEntry[] sample=[new(5,"session",plan.Replace("GT",token)),marker];
            Check(MarkerReport.Preview(null,sample,marker)!.Contains(display+"   /   Qualifying") &&
                MarkerReport.Playtest(null,sample).Contains(display+" 1"),"Cup class label "+token);
        }
        LogEntry[] typo=[new(5,"session",plan.Replace("GT","M2-CustomName")),marker];
        Check(MarkerReport.Preview(null,typo,marker)!.Contains("Driving   /   AI") &&
            !MarkerReport.Playtest(null,typo).Contains("CustomName"),"Reject unknown class text");
        string current=MarkerReport.Preview(null,[
            new(29_000,"sample","fps=47.1 p95Ms=19 p99Ms=105 maxFrameMs=207 framesOver50ms=2 · Private"),
            marker,
            new(31_000,"sample","fps=80.2 maxFrameMs=18 framesOver50ms=0"),
            new(31_001,"sample","fps=99.9 p95Ms=Private p99Ms=2 maxFrameMs=998 framesOver50ms=7"),
            new(31_002,"sample","fps=99.9 p95Ms=2 p99Ms=99999 maxFrameMs=999 framesOver50ms=8")
        ],marker)??"";
        Check(current.Contains("47.1–80.2") && current.Contains("207 ms") && !current.Contains("Private"),
            "read both legacy and percentile FPS samples, reject malformed histograms");
        const string frameStats="p95Ms=16 p99Ms=17 maxFrameMs=92 framesOver50ms=1 · scene=Menu renderer=Private";
        string recent=MarkerReport.Preview(null,[
            new(29_000,"sample","fps=61.9 minFps=10.9 maxFps=1000.0 "+frameStats),
            marker,
            new(31_000,"sample","fps=99.9 minFps=10.9 "+frameStats),
            new(31_001,"sample","fps=99.9 minFps=Private maxFps=81.2 "+frameStats),
            new(31_002,"sample","fps=99.9 minFps=10.9 maxFps=999999.0 "+frameStats),
            new(31_003,"sample","fps=99.9 minFps=10.9 maxFps=81.2 maxFrameMs=999 framesOver50ms=1")
        ],marker)??"";
        Check(recent.Contains("61.9–61.9") && recent.Contains("92 ms") && !recent.Contains("Private"),
            "use window averages from current FPS samples and reject incomplete or malformed ranges");
        var summary=MarkerReport.Playtest(null,[..events,
            new(36000,"session","Private Circuit · Truck · model 1 · livery 1 · Push lap · manual · 500 m"),
            new(37000,"driver","driver=manual phase=PUSH source=pad-axis previousSpeed=8x"),
            new(38000,"driver","driver=AI phase=PUSH source=pad-button previousSpeed=1x"),
            new(39000,"briefing","Simulated AI · 3 of 12 lines adopted on Standard"),
            new(40000,"briefing","Track limits · Lap 1 S1 · private"),
            new(41000,"sector","Lap 1 · S1 · private · driver=manual"),
            new(42000,"pit","Box requested · source=pad-button button=X")]);
        foreach(string value in new[]{"0.2-20261215.233423","Sessions 2","GT 1","Truck 1","Pad takeovers 1",
            "Handbacks to AI 1","Pad pit calls 1","You 1","3 adopted from 12","Track limits 1","F8 markers 1"})
            Check(summary.Contains(value),"Missing playtest total "+value);
        Check(!summary.Replace("Private AI tests","").Contains("private",StringComparison.OrdinalIgnoreCase),
            "launch summary disclosed personal content");
        Check(MarkerReport.Playtest(null,[marker]).Contains("Recent events only"),"truncated history scope");
        foreach(string value in new[]{"0.2-20261215.233423","Marker #19","GT","Qualifying","Director","Push",
            "155 km/h","79 °C","55.8–63.6","stalls 1","199 ms","Errors 1","Warnings 1","Managed exception","Shader"})
            Check(report.Contains(value),"Missing "+value);
        Check(!report.Contains("private",StringComparison.OrdinalIgnoreCase) && !report.Contains("Users") &&
            report.Split('\n').Length<=10,"No custom, device, log or path text");
        Check(MarkerReport.Preview(null,events,events[0])==null && MarkerReport.Preview(null,[],marker)==null,
            "Only a marker from this source");
        var editor=new LogEntry(30_003,"marker","#20 · Plan · None · Private driver=AI tyreC=800 camera=Chase ");
        LogEntry[] mixed=[new(0,"startup",startup),new(29_998,"session",plan),
            new(29_999,"warning","old"),new(30_000,"end",""),editor,new(30_004,"session",plan),
            new(30_005,"error","new"),new(long.MaxValue,"exit","")];
        string edit=MarkerReport.Preview(null,mixed,editor)??"";
        Check(edit.Contains("Plan") && edit.Contains("Errors 0") && edit.Contains("Warnings 0") &&
            !edit.Contains("GT") && !edit.Contains("Private") && !edit.Contains("800"),"No neighbouring sessions");
        mixed=[new(0,"startup",startup),new(29_000,"session",plan),new(29_001,"error","old"),
            new(29_002,"session",plan),marker,new(30_001,"session",plan),new(30_002,"error","new")];
        Check(MarkerReport.Preview(null,mixed,marker)!.Contains("Errors 0"),"Consecutive stints");

        Directory.CreateDirectory(root);
        string path=Path.Combine(root,"tracklab-20261215T000000.0000000Z-"+Guid.NewGuid().ToString("N")+".jsonl");
        using(var file=File.CreateText(path))
        {
            void Append(LogEntry e)=>file.WriteLine(JsonSerializer.Serialize(new{utc=DateTime.UtcNow,ms=e.Ms,kind=e.Kind,message=e.Message}));
            Append(events[0]);
            Append(events[1]);
            for(int i=0;i<600;i++) Append(new(10+i,"radio","Private"));
            file.WriteLine("{broken}");
            foreach(var e in events.Skip(2)) Append(e);
            file.Write("{");
        }
        var tail=RunLog.ReadRecent(path);
        Check(tail.Length==500 && MarkerReport.Preview(path,tail,marker)==report,
            "Recover headers older than live tail and skip damaged JSON");
        Check(MarkerReport.Preview(path,events,marker with { Ms=83 })==null,"Missing selection stays missing");

        // A custom name can itself resemble a syntactically valid session.
        // Use the application's rightmost metadata, never the owner's text.
        const string privateName=@"Marie 他 🔒 · Truck · model 1 · livery 1 · Long run · manual · garage";
        const string secret=@"D:\Users\Marie\Desktop\profile or /Users/Marie/Library, marie@example.org";
        var marked=new LogEntry(40_000,"marker",
            "#4 · driver=manual phase=PUSH lap=9 S2 km/h=82 tyreC=101 camera=Aerial order=Qualifying "+secret);
        LogEntry[] privateEntries=[
            new(0,"startup",startup+" · "+secret),
            new(1,"session",privateName+" · Formula · model 2 · livery 4 · Push lap · AI · 3000 m"),
            new(20_000,"exception","Managed Exception\n  at "+secret),
            new(38_500,"warning","Godot audio warning "+secret),
            marked,
            new(45_000,"stall","Frame 246 ms · "+privateName),
            new(45_001,"fatal",secret)
        ];
        string safe=MarkerReport.Preview(null,privateEntries,marked)??"";
        Check(safe.Contains("Formula   /   Push lap   /   manual") && safe.Contains("Camera Aerial") &&
            safe.Contains("246 ms") && safe.Contains("Errors 1") && safe.Contains("Warnings 1"),
            "Session metadata wins over a name that resembles metadata");
        foreach(var fragment in new[]{"Truck","Marie","他","🔒","Desktop","Library","@","Users"," at ","D:","fatal"})
            Check(!safe.Contains(fragment), "Custom names or exception detail leaked");
        Check(safe==MarkerReport.Preview(Path.Combine(root,"missing.jsonl"),privateEntries,marked),
            "Unavailable archive must use the same safe preview");
        var bad=new LogEntry(40_000,"marker",
            "#12345678 · driver=manual camera=DirectorMate km/h=5555 tyreC=1204 order=QualifyingPlus "+secret);
        string invalid=MarkerReport.Preview(null,[bad],bad)??"";
        Check(invalid.Contains("Marker #unknown") && invalid.Contains("Camera unknown") &&
            invalid.Contains("Pace order unknown") && invalid.Contains("unknown km/h") &&
            invalid.Contains("Tyres unknown") && !invalid.Contains("Marie"),"Unbounded token accepted");

        var editorMark=new LogEntry(50_000,"marker","#7 · Plan · None · SecretCircuit · points=8 · tool=Edit · selected=2");
        LogEntry[] editorEvents=[
            new(0,"startup",startup),
            new(25_000,"design","Opened SecretCircuit (8 points)"),
            new(31_000,"design","Opened SecretCircuit (8 points)"),
            new(32_000,"design","Road edit · Knot · point=2 points=8"),
            new(35_000,"design","Barrier edit rejected · reason=fewer than 2 points"),
            new(40_000,"design","Bridge built · span=2-3 · mode=auto · deck=12m · adjusted=1"),
            new(44_000,"design","Terrain edit · tool=Raise radius=40m step=2m · strokes=1"),
            new(48_000,"design","Editor undo · points=8 closed=True strokes=0 bridges=1"),
            editorMark,
            new(51_000,"design","Saved SecretCircuit")
        ];
        string editorPreview=MarkerReport.Preview(null,editorEvents,editorMark)??"";
        Check(editorPreview.Contains("View   /   Plan") &&
            editorPreview.Contains("Editor actions 6   /   Rejected 1   /   Undos 1") &&
            editorPreview.Contains("Recent edits   /   Barrier rejected, Bridge built, Terrain edit, Undo") &&
            !editorPreview.Contains("SecretCircuit"),
            "Editor F8 preview summarizes sanitized design actions and redacts circuit names");
        string editorSummary=MarkerReport.Playtest(null,editorEvents);
        Check(editorSummary.Contains("Editor actions 8   /   Rejected 1   /   Undos 1") &&
            !editorSummary.Contains("SecretCircuit"),
            "F9 playtest summary counts editor actions and redacts circuit names");
        Check(!summary.Contains("Editor actions"),
            "F9 playtest summary omits editor line when no design events occurred");
        Console.WriteLine("F8 reports pass private names, exception paths, malformed records and session boundaries.");
    }
}
