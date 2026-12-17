using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    bool pauseHelp;
    int comparisonChannel;
    float PauseLeft => (Size.X-Math.Min(Size.X-32,1010))/2;
    float PauseTop => (Size.Y-532)/2;
    static string SplitLabel(float value) => value<=0?"—":Number(ClockMs(value)/1000f,"0.000");

    void PauseDashboard()
    {
        float left=PauseLeft,y=PauseTop,right=Size.X-left;
        var panel=new Rect2(left,y,right-left,532);
        Box(new(Vector2.Zero,Size),new Color("070913aa"));
        FloatBox(panel,16);
        Box(panel,Panel,16);
        Line(left+264,y+22,left+264,y+510,Divider);
        float x=left+22;
        Label("Paused",x,y+40,26,Text,bold);
        IconButton(new(x+141,y+20,38,38),"settings",GraphicsOptions,"Graphics  ·  F10");
        IconButton(new(x+182,y+20,38,38),DisplayIcon,ToggleFullScreen,DisplayHint);
        Button(new(x,y+80,110,46),"Resume",()=>PauseRace(false),"play",true,padDefault:true);
        Button(new(x+118,y+80,102,46),"Pit wall",practice==null?TogglePitPanel:null);
        Button(new(x,y+134,220,40),"Return to pit box",practice==null?()=>{RecoverCar();PauseRace(false);}:null);
        Button(new(x,y+182,220,40),pauseHelp?"Back to timing":"Driving controls",practice==null?()=>pauseHelp=!pauseHelp:null);
        Button(new(x,y+230,220,40),"Force crash…",CanStageCrash?AskCrash:null,
            hint:CanStageCrash?"Stage a crash and recovery":"Unavailable during practice or recovery");
        Line(x,y+292,x+220,y+292,Divider);
        Button(new(x,y+310,220,38),"Exit to editor",EndSession);
        Button(new(x,y+356,220,38),"Start screen",GoHome);
        Button(new(x,y+402,220,38),"Exit game",RequestExit,"power");
        Button(new(x,y+464,82,36),"Flags",()=>Desk(1),"flag");
        Button(new(x+88,y+464,64,36),"Log",()=>Desk(0));
        Button(new(x+158,y+464,62,36),"Mix",ToggleMix);
        float l=left+290,r=right-26;
        Label(track.Name,l,y+38,23,Text,bold,0,r-l-188);
        Label($"{CarNames[ClassId]}   /   LAP {race.Lap:00}",r,y+39,13,Dim,bold,1);
        if(pauseHelp || practice!=null)
        {
            string[] keys=usingPad
                ? ["Left stick   Steer","LT   Brake      RT   Accelerate",padButtons[3]+"   Change driver",
                    padButtons[0]+"   Camera",padButtons[1]+"   Pit request","D-pad   Move      A   Select      B   Back"]
                : ["Arrows or WASD   Drive      Space   Brake","Tab   Change driver      C   Camera      V   Filter",
                    "H   HUD      J   Compare lines      G   Ghost      B   Line","P   Pit request      E   Pit wall      F   Speed      1–4   AI pace",
                    "M   Sound      F6   Mix      F7   Flags      F8   Mark      F9   Log","F10   Graphics      F11   Full screen      Esc   Resume"];
            Label("DRIVING CONTROLS",l,y+99,13,High,bold);
            for(int i=0;i<keys.Length;i++) Label(keys[i],l,y+148+i*49,16,Text,medium,0,r-l);
            if(practice!=null) Label("Full lap comparisons are available in Hotlap.",l,y+484,14,Dim);
            return;
        }
        Label("SESSION BESTS",l,y+77,12,High,bold);
        string shared=fastestDriver==3?"Assisted session best   "+TimeLabel(race.BestLap):"";
        Label(shared,r,y+77,13,Dim,bold,1);
        DrawComparisonTimes(sessionTimes,l,y+93,r,false);
        Line(l,y+462,r,y+462,Divider);
        string status=runId.Length==0?"Recording off or unavailable":coach==null || pendingLessons!=null?"Loading lines…":
            $"{race.DemonstrationCount} active   ·   {coach.PendingCount} pending";
        string summary=sessionMap?.Summary??"";
        bool lessons=coach!=null && sessionMap!=null && (race.DemonstrationCount>0 || coach.PendingCount>0);
        Label(summary==""?"AI LEARNING":summary,l,y+483,13,summary==""?High:Text,bold,0,r-l-(lessons?282:216));
        if(lessons) Button(new(r-270,y+467,270,32),status+"   /   Next lesson ›",()=>sessionMap!.NextLesson(coach!),
            hint:"Find the next saved or pending line on the map");
        else Label(status,r,y+483,13,Dim,bold,1);
        var turn=sessionMap is {Cursor:>=0} map?map.TurnAt(map.Cursor):null;
        string tip=sessionMap?.ShowIncident==true?"Red marks the track limit. The timing table still shows your session bests.":
            turn is {} t?LessonDetail(t.Number,coach?.Lesson(t.Number-1)):
            coach?.Lesson(latestLearned) is {Active:true} lesson?LessonDetail(latestLearned+1,lesson):
            techniqueNote.Length>0?techniqueNote:
              lessonTrials!=null?"Testing your saved corners on a private AI lap…":
              runId.Length==0?"Enable recording in Run history before starting your next session.":
              "Clean corners can teach the AI even when the lap is invalid.";
        Label(tip,l,y+506,13,Dim,medium,0,r-l);
    }

    // The plotted laps and the coach's saved 120 Hz evidence can come from
    // different passes. Keep the two verdicts distinct.
    static string LessonDetail(int turn,CornerLesson? lesson)
    {
        string prefix=$"T{turn}   ·   ";
        if(lesson is {Active:true})
        {
            if(lesson.ExitVerified) return prefix+$"AI using your exit   ·   Test lap {lesson.VerifiedLapGain:F3} s faster";
            if(lesson.Simulated && lesson.VerifiedLapGain>.01f)
                return prefix+$"AI using your line   ·   Corner gain {lesson.Gain:F3} s   ·   Test lap gain {lesson.VerifiedLapGain:F3} s";
            return prefix+$"AI using your saved line   ·   You gained {lesson.Gain:F3} s vs {(lesson.Simulated?"AI test":"AI")}";
        }
        if(lesson is {Pending:true}) return prefix+(lesson.CheckExit?"Faster exit saved   ·   Waiting for an AI lap test":
            "Your line is saved   ·   Waiting for an AI reference");
        if(lesson is {Regressions:>=2}) return prefix+"AI reverted after two slower or invalid attempts.";
        if(lesson is {Simulated:true,Human:not null}) return prefix+lesson.TrialVerdict();
        if(lesson?.ManualBest!=null) return prefix+"Clean pass recorded   ·   AI kept its line.";
        return prefix+"Take control before entry and stay on track through the exit to teach this turn.";
    }

    // The session board never writes estimates to the player's record or ghost.
    static (float time,string mark) SessionCell(SessionComparison.Driver d,int i)
    {
        if(d.Best[i]>0) return (d.Best[i],"");
        if(d.Clean[i]>0) return (d.Clean[i],"†");
        return (d.Observed[i],d.Observed[i]>0?"*":"");
    }

    void DrawComparisonTimes(SessionComparison data,float x,float y,float right,bool history)
    {
        float w=right-x, row=history?23:28;
        Color human=paletteIndex==3?new("ac4300"):HumanPaint, ai=paletteIndex==3?new("007184"):AiPaint;
        float a=x+.405f*w,b=x+.646f*w;
        Label("BEST",x+10,y+11,12,Dim,bold);
        Label("YOU",a,y+11,12,human,bold,1);
        Label("AI",b,y+11,12,ai,bold,1);
        Label("QUICKER BY",right-10,y+11,12,Dim,bold,1);
        bool hasClean=false,hasObserved=false;
        for(int i=0;i<4;i++)
        {
            float cy=y+24+(i+.5f)*row;
            var u=SessionCell(data.You,i);
            var v=SessionCell(data.AI,i);
            hasClean|=u.mark=="†" || v.mark=="†";
            hasObserved|=u.mark=="*" || v.mark=="*";
            if(i%2==0) Box(new(x,cy-row/2,w,row),Dark,4);
            Label(i==0?"Lap":"S"+i,x+10,cy,14,Text,bold);
            string Value((float time,string mark) cell)=>cell.time<=0?"—":
                (i==0?TimeLabel(cell.time):SplitLabel(cell.time))+cell.mark;
            Label(Value(u),a,cy,15,Text,bold,1);
            Label(Value(v),b,cy,15,Text,bold,1);
            long ms=ClockMs(u.time)-ClockMs(v.time);
            bool both=u.time>0 && v.time>0;
            string gap=!both?"—":ms==0?"Even":(ms<0?"You  ":"AI  ")+Number(Math.Abs(ms)/1000f,"0.000")+" s";
            bool unofficial=u.mark=="*" || v.mark=="*";
            Label(gap+(both && unofficial?"*":""),right-10,cy,14,
                !both || ms==0 || unofficial?Dim:ms<0?human:ai,bold,1);
        }
        float top=y+24+4*row;
        string guide=hasClean?"† Clean sector on a shared or untimed lap.  ":"";
        guide+=hasObserved?"* Untimed observation. Excluded from records.":"";
        if(guide=="") guide="Solo laps only. Each sector can come from a different lap.";
        Label(guide,x+4,top+14,12,Dim,medium,0,w-8);
        LinkedTelemetry(data,history?historyMap:sessionMap,x,top+32,right,history,human,ai);
    }
}
