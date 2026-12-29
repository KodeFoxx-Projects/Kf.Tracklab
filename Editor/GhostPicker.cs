using Godot;
using System;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    const int GhostRows=4;
    Rect2 ghostPickerButton,ghostReturnArea;
    GhostEntry[] ghostOptions=[],matchingGhosts=[];
    GhostEntry? deletingGhost;
    bool matchingOnly;
    int ghostPage,fasterGhosts;
    string ghostNotice="";
    GhostEntry[] VisibleGhosts=>matchingOnly?matchingGhosts:ghostOptions;
    int LastGhostPage=>Math.Max(0,(VisibleGhosts.Length-1)/GhostRows);

    static string GhostStart(GhostEntry lap)=>
        (lap.Time?.ToString()??"Time unknown")+"   ·   "+
        (lap.RubberedIn switch { true=>"Rubbered in", false=>"Green", _=>"Fixed surface" });

    void OpenGhostPicker()
    {
        ghostNotice="";
        ghostPage=0;
        matchingOnly=false;
        deletingGhost=null;
        ReloadGhosts();
        if(hotlapPlan.Target is {} selected)
            ghostPage=Math.Max(0,Array.FindIndex(ghostOptions,lap=>lap.Id==selected.Id))/GhostRows;
        Open(Dialog.GhostLibrary);
    }

    void ReloadGhosts()
    {
        ghostOptions=ListGhosts(hotlapPlan);
        matchingGhosts=ghostOptions.Where(lap=>lap.Matches).ToArray();
        var target=hotlapPlan.Target??matchingGhosts.FirstOrDefault();
        fasterGhosts=target==null?0:ghostOptions.Count(lap=>LapClock.Milliseconds(lap.Seconds)<LapClock.Milliseconds(target.Seconds));
        ghostPage=Math.Min(ghostPage,LastGhostPage);
    }

    void StepGhostPage(int step)
    {
        if(deletingGhost!=null) return;
        int next=Math.Clamp(ghostPage+step,0,LastGhostPage);
        if(next==ghostPage) return;
        ghostPage=next;
        targets.Clear();
        QueueRedraw();
    }

    void BackFromGhostPicker()
    {
        targets.Clear();
        if(deletingGhost!=null)
        {
            deletingGhost=null;
            QueueRedraw();
            return;
        }
        Open(Dialog.StartReview);
    }

    // Recording and selection stay local to this review until Start hotlap.
    void PickGhost(bool record,GhostEntry? lap=null)
    {
        hotlapPlan.RecordGhost=record;
        hotlapPlan.Target=lap;
        BackFromGhostPicker();
    }

    void DrawGhostPicker()
    {
        if(deletingGhost is {} pending) { DrawDeleteGhost(pending); return; }
        var size=new Vector2(844,556);
        var panel=new Rect2((Size-size)/2,size);
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+26,y=panel.Position.Y,w=size.X-52,r=x+w;
        var plan=hotlapPlan;
        var rows=VisibleGhosts;
        bool available=!plan.Variable, enabled=plan.RecordGhost??ghostEnabled;
        Label("Ghost laps",x,y+35,23,Text,bold);
        Label(track.DisplayTitle+"   ·   "+CarNames[ClassId]+"   /   "+CurrentModel,r,y+35,15,Dim,bold,1,w-165);
        Choice(new(x,y+64,310,40),[$"All laps  ({ghostOptions.Length})",$"Matching  ({matchingGhosts.Length})"],
            matchingOnly?1:0,n=>{
                matchingOnly=n==1;
                ghostPage=0;
                targets.Clear();
                QueueRedraw();
            });
        Button(new(r-279,y+64,91,40),"Off",available?()=>PickGhost(false):null,
            hint:"Turn off playback and recording for this setup");
        Button(new(r-177,y+64,177,40),"Automatic best",available?()=>PickGhost(true):null,
            hint:"Follow your fastest matching ghost");

        string status=!available?"Changing weather pauses recording and playback. Choose fixed weather to race a ghost.":
            !enabled?"Ghosts are off. Choose a lap or Automatic best to start recording.":
            plan.Target is {} chosen?$"Selected   ·   {TimeLabel(chosen.Seconds)}   ·   {chosen.Run}":
            matchingGhosts.Length==0?"Automatic best   ·   Waiting for your first matching lap.":
            $"Automatic best   ·   {TimeLabel(matchingGhosts[0].Seconds)}   ·   {matchingGhosts[0].Run}";
        bool faster=available && enabled && ghostNotice=="" && fasterGhosts>0;
        Label(ghostNotice!=""?ghostNotice:status,x,y+129,15,ghostNotice!=""||!available?Warning:Text,bold,0,faster?w-190:w);
        if(faster) Label(fasterGhosts==1?"1 faster lap":$"{fasterGhosts} faster laps",r,y+129,15,High,bold,1);
        Label("Fastest first. Comparing a lap from different conditions leaves your setup and records unchanged.",x,y+152,14,Dim);

        menuList=new(x,y+173,w,264);
        if(rows.Length==0)
        {
            Box(menuList,Ink,10);
            Label(ghostOptions.Length==0?"No compatible laps yet":"No matching laps",
                menuList.GetCenter().X,y+282,21,Text,bold,.5f);
            Label(ghostOptions.Length==0?"Ghosts need the same layout, road finish and car class.":
                "Choose All laps to compare a run in different conditions.",menuList.GetCenter().X,y+314,15,Dim,medium,.5f);
        }
        int start=ghostPage*GhostRows;
        int end=Math.Min(start+GhostRows,rows.Length);
        string? selectedId=enabled?(plan.Target??matchingGhosts.FirstOrDefault())?.Id:null;
        int focus=Array.FindIndex(rows,start,end-start,lap=>lap.Id==selectedId);
        for(int i=start;i<end;i++)
        {
            var lap=rows[i];
            bool selected=lap.Id==selectedId;
            float top=menuList.Position.Y+(i-start)*66;
            Rect2 row=new(x,top,w-103,58),remove=new(r-92,top+9,92,40);
            Box(row,selected?Active:available && Hot(row)?Divider:Ink,8);
            Label(TimeLabel(lap.Seconds),x+14,top+18,18,Text,bold);
            Label(lap.Matches?"Match":"Compare",x+14,top+40,13,lap.Matches?Dim:Warning);
            Label(lap.Run,x+157,top+18,15,Text,bold,0,174);
            Label(lap.Lap is {} n?$"Lap {n}":"Lap number unknown",x+157,top+40,13,Dim);
            Label(lap.Condition,x+351,top+18,15,Text,bold,0,222);
            Label(GhostStart(lap),x+351,top+40,13,Dim,medium,0,239);
            Label(!available?"Paused":selected?"Selected":"Use lap",row.End.X-15,top+29,14,selected?High:Dim,bold,1);
            Register(row,available?()=>PickGhost(true,lap):null,"Race this ghost",i==Math.Max(start,focus)?PadFocus.Initial:PadFocus.Item);
            Button(remove,"Delete",()=>{
                deletingGhost=lap;
                ghostReturnArea=remove;
                targets.Clear();
                QueueRedraw();
            },hint:"Delete this recording");
        }
        Label(available?"Drive a full, clean manual lap with ghosts on to save it, even if it’s slower.":
            "You can still review or delete saved laps while ghosts are paused.",x,y+455,14,Dim);
        Line(x,y+477,r,y+477,Divider);
        Button(new(x,y+493,124,40),"Back",CancelDialog,padDefault:!available||rows.Length==0);
        if(LastGhostPage>0)
        {
            Label(usingPad?"LB / RB   Change page":"PgUp / PgDn   Change page",x+151,y+513,13,Dim);
            Button(new(r-312,y+493,100,40),"Previous",ghostPage>0?()=>StepGhostPage(-1):null);
            Label($"{ghostPage+1}   /   {LastGhostPage+1}",r-156,y+513,14,Text,bold,.5f);
            Button(new(r-100,y+493,100,40),"Next",ghostPage<LastGhostPage?()=>StepGhostPage(1):null);
        }
    }

    void DrawDeleteGhost(GhostEntry lap)
    {
        var size=new Vector2(550,250);
        var panel=new Rect2((Size-size)/2,size);
        Register(panel);
        FloatBox(panel,15);
        Box(panel,Panel,15);
        float x=panel.Position.X+26,y=panel.Position.Y;
        Label("Delete this ghost?",x,y+38,22,Text,bold);
        Label($"{TimeLabel(lap.Seconds)}   ·   {lap.Run}"+(lap.Lap is {} n?$"   ·   Lap {n}":""),
            x,y+81,16,Text,bold,0,498);
        Label($"{lap.Condition}   ·   {GhostStart(lap)}",x,y+108,15,Dim);
        Label("Your best time, telemetry and other laps will stay.",x,y+150,15,Text);
        Button(new(x,y+184,143,40),"Cancel",CancelDialog,padDefault:true);
        Button(new(x+327,y+184,171,40),"Delete ghost",()=>{
            if(DeleteGhost(lap))
            {
                if(hotlapPlan.Target?.Id==lap.Id) hotlapPlan.Target=null;
                ghostReturnArea=default;
                ghostNotice="";
                ReloadGhosts();
            }
            else ghostNotice="Could not delete the ghost. Please try again.";
            BackFromGhostPicker();
        },primary:true);
    }
}
