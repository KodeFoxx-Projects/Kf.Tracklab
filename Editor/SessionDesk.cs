using Godot;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    bool deskOpen, logPinned;
    int deskTab, logOffset, logFilter, logSource, rowCount, selectedLog=-1;
    long logRevision=-1;
    string[] archives=[];
    LogEntry[] entries=[], filtered=[];
    Task<LogEntry[]>? loadingRun;
    Task<string?>? pendingReport;
    string? report;
    bool copiedReport;
    const int EditorFilter = 1, MarksFilter = 5;
    static readonly string[] Filters=["All","Editor","On track","Radio","Issues","Marks"];
    Rect2 DeskArea => new(Size.X-500,71,478,Math.Min(604,Size.Y-176));
    Rect2 PinnedArea => new(Size.X-401,228,377,141);

    void Desk(int tab)
    {
        if(logPinned && logSource!=0) SelectLog(0);
        if(deskOpen && deskTab==tab) {deskOpen=false;QueueRedraw();return;}
        deskOpen=true;
        deskTab=tab;
        if(tab==0)
        {
            archives=playtest?.PreviousRuns()??[];
            if(logSource>archives.Length) logSource=0;
            SelectLog(logSource);
        }
        QueueRedraw();
    }
    void SelectLog(int index)
    {
        CloseReport();
        logSource=index;
        logOffset=0;
        logRevision=-1;
        selectedLog=-1;
        entries=filtered=[];
        string? path=index>0?archives[index-1]:null;
        loadingRun=path==null ? null : Task.Run(()=>RunLog.ReadRecent(path));
        PollDesk(0);
    }
    void ApplyFilter(bool reset)
    {
        if(reset) {logOffset=0;selectedLog=-1;}
        LogEntry? selected=selectedLog>=0 && selectedLog<filtered.Length?filtered[selectedLog]:null;
        // A live ring buffer stays at 500 entries even as new rows arrive.
        // Follow the visible event, not the change in buffer length.
        LogEntry? anchor=logOffset>0 && logOffset<filtered.Length?filtered[logOffset]:null;
        filtered=entries.Where(e=>logFilter switch {
            EditorFilter=>e.Kind=="design",
            2=>e.Kind is "session" or "sector" or "lap" or "pit" or "flag" or "driver" or "driver-error" or "tyres" or "impact" or "recovery" or "heat" or "board" or "lights" or "pace" or "stunt" or "coaching",
            3=>e.Kind=="radio",
            4=>e.Kind is "warning" or "error" or "exception" or "fatal" or "stall" or "crash",
            MarksFilter=>e.IsMark,
            _=>true
        }).Reverse().ToArray();
        if(selected is LogEntry item) selectedLog=Array.IndexOf(filtered,item);
        if(anchor is LogEntry top)
        {
            int found=Array.IndexOf(filtered,top);
            logOffset=found<0?filtered.Length:found;
        }
        logOffset=Math.Clamp(logOffset,0,Math.Max(0,filtered.Length-Math.Max(1,rowCount)));
        QueueRedraw();
    }
    void PollDesk(float dt)
    {
        if(previewTime>0 && !racePaused) previewTime=Math.Max(0,previewTime-dt);
        if(playtest==null || !(deskOpen && deskTab==0 || logPinned)) return;
        if(pendingReport is { IsCompleted:true } preview)
        {
            report=preview.IsCompletedSuccessfully?preview.Result:null;
            pendingReport=null;
            if(report==null) Notify("Marker unavailable");
            QueueRedraw();
        }
        if(loadingRun is { IsCompleted:true } task)
        {
            loadingRun=null;
            entries=task.IsCompletedSuccessfully?task.Result:[];
            ApplyFilter(true);
        }
        if(logSource!=0 || logRevision==playtest.Revision) return;
        logRevision=playtest.Revision;
        entries=playtest.Snapshot();
        ApplyFilter(false);
    }
    bool InLogReport=>deskTab==0 && (report!=null || pendingReport!=null);
    bool DeskInput(InputEvent e)
    {
        if(deskTab!=0 || InLogReport) return false;
        if(e is InputEventPanGesture p && DeskArea.HasPoint(p.Position))
        {
            if(Math.Abs(p.Delta.Y)>=Math.Abs(p.Delta.X))
            {
                int step=ListStep(p.Delta.Y,1.5f);
                if(step!=0) ScrollLog(step);
            }
            return true;
        }
        if(e is not InputEventMouseButton { Pressed:true, ButtonIndex:MouseButton.WheelDown or MouseButton.WheelUp } m ||
            !DeskArea.HasPoint(m.Position)) return false;
        ScrollLog(m.ButtonIndex==MouseButton.WheelDown?2:-2);
        return true;
    }
    void ScrollLog(int amount)
    {
        logOffset=Math.Clamp(logOffset+amount,0,Math.Max(0,filtered.Length-rowCount));
        selectedLog=-1;
        QueueRedraw();
    }

    static string When(LogEntry entry)=>TimeSpan.FromMilliseconds(entry.Ms%86_400_000).ToString(@"hh\:mm\:ss",CultureInfo.InvariantCulture);
    static string Kind(LogEntry entry)=>entry.Kind.ToUpperInvariant();
    void DrawDesk()
    {
        if(!deskOpen)
        {
            if(logPinned && !home && dialog==Dialog.None && !(view==View.Race && racePaused))
            {
                float a=PinnedArea.Position.X,b=PinnedArea.Position.Y;
                Glass(a,b,377,141,.9f,.77f);
                Dot(new(a+16,b+18),4,GoColor);
                Label("LIVE LOG     /     F9",a+29,b+18,12,White,bold);
                Label("Unpin",a+360,b+18,13,White,bold,1);
                Register(PinnedArea,()=>Desk(0),"Expand session log");
                Register(new(a+308,b,69,34),()=>{logPinned=false;QueueRedraw();});
                for(int i=0;i<Math.Min(4,filtered.Length);i++)
                {
                    var item=filtered[i];
                    Label(Kind(item),a+13,b+46+26*i,11,Soft,bold,0,82);
                    Label(item.Message,a+103,b+46+26*i,12,White,medium,0,259);
                }
            }
            return;
        }
        var body=DeskArea;
        float x=body.Position.X+17,y=body.Position.Y,r=body.End.X-17;
        drawingDialog=true;
        FloatBox(body,12); Box(body,Panel,12);
        Register(body);
        Button(new(x,y+14,171,38),"Session log   F9",()=>{if(deskTab!=0) Desk(0);},"log",deskTab==0);
        Button(new(x+181,y+14,166,38),"Flag guide   F7",()=>{if(deskTab!=1) Desk(1);},"flag",deskTab==1);
        IconButton(new(r-32,y+13,36,38),"close",()=>Desk(deskTab),"Close  ·  Esc");
        if(deskTab==1)
        {
            float step=(body.Size.Y-119)/(Signals.Length-1);
            Label(view==View.Race?"Choose a flag to preview it for three seconds.":"Hotlap signals     /     Blue requires passing traffic.",x,y+76,13,Dim);
            for(int i=1;i<Signals.Length;i++)
            {
                var flag=(TrackFlag)i;
                var area=new Rect2(x-4,y+95+step*(i-1),452,step-1);
                bool present=view==View.Race && race.Flag==flag;
                Box(area,present?Active:Hot(area)?Hover:i%2==0?Panel:Ink,4);
                float mid=area.GetCenter().Y;
                FlagTile(x+7,mid-12,flag);
                Label(Signals[i].Title,x+55,mid,13,present?High:Text,bold);
                Label(Signals[i].Instruction,x+174,mid,13,Dim,medium,0,268);
                if(view==View.Race) Register(area,()=>{
                    sampleFlag=flag; previewTime=3;
                    playtest?.Write("flag-test",flag.ToString());
                    deskOpen=false; hudHidden=false;
                    QueueRedraw();
                },pad:PadFocus.Item);
            }
        }
        else if(pendingReport!=null || report!=null) DrawReport(x,y,r,body.End.Y);
        else
        {
            string source=logSource==0?"This run  ·  Live":ArchiveName(archives[logSource-1]);
            Button(new(x,y+66,39,32),"‹",logSource<archives.Length?()=>SelectLog(logSource+1):null,hint:"Older run");
            Label(source,x+51,y+82,13,Text,bold,0,185);
            Button(new(x+231,y+66,39,32),"›",logSource>0?()=>SelectLog(logSource-1):null,hint:"Newer run");
            Button(new(r-168,y+66,103,32),"Run report",loadingRun==null?PreviewPlaytest:null,
                hint:"Preview a private summary of all stints in this launch");
            Button(new(r-59,y+66,59,32),logPinned?"Unpin":"Pin",()=>{
                logPinned=!logPinned;
                if(logPinned) {logFilter=0;SelectLog(0);deskOpen=false;}
            },hint:logPinned?"Unpin live log":"Pin live log while driving");
            Choice(new(x,y+110,444,34),Filters,logFilter,i=>{logFilter=i;ApplyFilter(true);});
            rowCount=(int)((body.Size.Y-282)/30);
            int end=Math.Min(filtered.Length,logOffset+rowCount);
            if(end==0) Label(loadingRun!=null?"Reading run…":"No matching events yet",x,y+181,14,Dim);
            for(int i=logOffset;i<end;i++)
            {
                int row=i;
                var item=filtered[i];
                var slot=new Rect2(x-4,y+154+(i-logOffset)*30,452,29);
                if(selectedLog==i || Hot(slot) || (i&1)==0) Box(slot,selectedLog==i?Active:Hot(slot)?Hover:Ink,3);
                float cy=slot.GetCenter().Y;
                Label(When(item),x+4,cy,12,Dim);
                Label(Kind(item),x+73,cy,11,item.Kind is "error" or "warning" or "stall"?Warning:High,bold,0,85);
                Label(item.Message,x+165,cy,12,Text,medium,0,274);
                Register(slot,()=>{selectedLog=row; QueueRedraw();},pad:PadFocus.Item);
            }
            float bottom=body.End.Y;
            LogEntry? marker=null;
            if(end>0)
            {
                int idx=selectedLog>=logOffset && selectedLog<end?selectedLog:logOffset;
                if(filtered[idx].Kind=="marker") marker=filtered[idx];
                string detail=filtered[idx].Message;
                for(int line=0;line<3 && detail.Length>0;line++)
                {
                    int n=Math.Min(62,detail.Length);
                    if(n<detail.Length && detail.LastIndexOf(' ',n) is int space && space>32) n=space;
                    Label(detail[..n],x,bottom-110+17*line,12,Text,medium,0,440);
                    detail=detail[n..].TrimStart();
                }
            }
            Button(new(x,bottom-51,45,34),"↑",logOffset>0?()=>ScrollLog(-rowCount):null);
            Button(new(x+50,bottom-51,45,34),"↓",end<filtered.Length?()=>ScrollLog(rowCount):null);
            Label($"{(end>0?logOffset+1:0)}–{end} / {filtered.Length}",x+105,bottom-34,12,Dim);
            if(marker is LogEntry moment)
                Button(new(r-265,bottom-51,150,34),"Preview report",()=>PreviewReport(moment),primary:true);
            else Button(new(r-225,bottom-51,88,34),"Latest",()=>ScrollLog(-500));
            Button(new(r-107,bottom-51,107,34),"Show file",()=>
            {
                if(logSource==0) { Bookmark(true); return; }
                string path=archives[logSource-1];
                if(OS.ShellShowInFileManager(playtest?.ArchiveReport(path)??path)!=Error.Ok)
                    Notify("Could not open the logs folder");
            },hint:"Show this session’s text log or its original JSONL file");
        }
        drawingDialog=false;
        if(body.HasPoint(pointer)) MouseDefaultCursorShape=Hit(pointer)?.Click!=null?CursorShape.PointingHand:CursorShape.Arrow;
    }

    void PreviewPlaytest()
    {
        var snapshot=entries;
        var live=logSource==0?playtest:null;
        var path=logSource==0?null:archives[logSource-1];
        pendingReport=Task.Run<string?>(()=>MarkerReport.Playtest(live?.FlushedPath() ?? path,snapshot));
        QueueRedraw();
    }

    void PreviewReport(LogEntry marker)
    {
        var snapshot=entries;
        var live=logSource==0?playtest:null;
        var path=logSource==0?null:archives[logSource-1];
        pendingReport=Task.Run(()=>MarkerReport.Preview(live?.FlushedPath() ?? path,snapshot,marker));
        QueueRedraw();
    }

    void CloseReport()
    {
        pendingReport=null;
        report=null;
        copiedReport=false;
        QueueRedraw();
    }

    void DrawReport(float x,float y,float right,float bottom)
    {
        Label("Private report",x,y+83,20,Text,bold);
        Label("Names, paths and raw messages are excluded.",x,y+111,14,Dim);
        Button(new(x,bottom-51,112,34),"Back to log",CloseReport);
        if(report is not string text)
        {
            Label("Reading events…",x,y+166,14,Dim);
            return;
        }
        bool available=DisplayServer.HasFeature(DisplayServer.Feature.Clipboard);
        Label(!available?"Clipboard unavailable":copiedReport?"Copied to clipboard":"Only the text below will be copied.",
            x,y+132,14,copiedReport?High:Dim);
        var lines=text.Split('\n');
        float step=Math.Min(29,(bottom-y-255)/Math.Max(1,lines.Length-1));
        Box(new Rect2(x,y+152,right-x,bottom-y-216),Ink,6);
        for(int i=0;i<lines.Length;i++)
        {
            int px=14;
            while(px>10 && Measure(lines[i],px,medium)>right-x-24) --px;
            Label(lines[i],x+12,y+171+i*step,px,i==0?High:Text,medium);
        }
        Button(new(right-155,bottom-51,155,34),"Copy report",available?()=>{
            DisplayServer.ClipboardSet(text);
            copiedReport=true;
            QueueRedraw();
        }:null,primary:true);
    }

    static string ArchiveName(string path)
    {
        string name=System.IO.Path.GetFileName(path);
        return name.Length>=24 && DateTime.TryParseExact(name.Substring(9,15),"yyyyMMdd'T'HHmmss",
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var stamp)
            ?stamp.ToLocalTime().ToString("dd MMM yyyy   HH:mm:ss",CultureInfo.InvariantCulture):"Earlier run";
    }
}
