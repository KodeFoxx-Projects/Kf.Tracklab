using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    static string TimeLabel(float seconds) => LapClock.Label(seconds);
    string TimingStatusText => race.IsPractice ? "Corner practice" :
        race.StagingCrash ? "Crash demo" :
        inRecovery || race.NeedsRecovery ? "Recovery" :
        race.Phase=="SERVICE" ? "Service" :
        race.PitRequested ? "In lap" :
        changingWeather ? "Weather practice" :
        race.LapLimit is {} limit ? $"Track limits · T{limit.Turn}" :
        !race.LapValid ? "Lap invalid" :
        !race.FlyingLap ? race.NextLapTimed ? "Timing starts at the line" : "Warm-up lap next" :
        owners==3 ? "Shared lap" : "Timed";

    string TimingReasonText => race.LapLimit is {} limit ?
        $"S{limit.Sector} · after T{limit.Turn} · all tyres outside" :
        race.IsPractice ? "Finish the drill to return to hotlap." :
        inRecovery || race.NeedsRecovery || race.StagingCrash ? "Return to the pits to try again." :
        race.PitRequested ? "Timing resumes after service and a full crossing." :
        changingWeather ? "Weather → fixed conditions. Restart resets session times." :
        !race.LapValid ? "Try again at the next clean crossing." :
        !race.FlyingLap ? race.NextLapTimed ? "Cross the line to start your first full lap." :
            "Pit wall → Time next lap to skip preparation." :
        owners==3 ? "Clean sectors count. Stay in control from the next line for a solo lap." :
        "Stay within the white lines for a solo best.";
    static readonly Color White = new("ffffff"), Soft = new("d1d7de"), Shade = new("070a12"),
        FastestInk = new("e4aaff"), GlassEdge = new("ffffff30");
    readonly TimingResult[] timingResults=new TimingResult[4];
    // HotLap already includes the current result by the time the gate is
    // reported. Hold the previous session leader, including shared laps.
    readonly float[] timingLeaders=new float[4];
    TimingResult GateResult(int index,float time,int driver)=>driver switch
    {
        1=>LapClock.Compare(time,sessionTimes.AI.Best[index],timingLeaders[index]),
        2=>LapClock.Compare(time,sessionTimes.You.Best[index],timingLeaders[index]),
        _=>TimingResult.None
    };
    static Color ResultInk(TimingResult result)=>result switch
    {
        TimingResult.Fastest=>FastestInk, TimingResult.Personal=>new("72f09d"),
        TimingResult.Slower=>new("ffdc61"), _=>White
    };
    static string ResultTag(TimingResult result)=>result switch
    {
        TimingResult.Fastest=>"TOP", TimingResult.Personal=>"PB",
        TimingResult.Slower=>"+", TimingResult.Equal=>"=", _=>""
    };
    static readonly string[] CameraNames = ["Chase","Top-down","Circuit","TV","Onboard"];
    float controlsTime;
    bool hudHidden;

    void NextBroadcast()
    {
        SetBroadcast((broadcast+1)%BroadcastNames.Length);
        playtest?.Write("camera",DrivingContext());
        SavePreferences(); controlsTime=2.4f; QueueRedraw();
    }
    void ToggleHud()
    {
        hudHidden=!hudHidden;
        controlsTime=hudHidden?0:3.6f;
        QueueRedraw();
    }
    // A compact broadcast graphic stays legible against bright sky and white kerbs.
    // Using a dark fade also keeps the timing colours consistent in every app theme.
    void Glass(float x,float y,float width,float height,float from=.78f,float to=.54f,float cut=10)
    {
        var a=new Color(Shade,from);
        var b=new Color(Shade,to);
        DrawPolygon(new Vector2[]{new(x,y),new(x+width,y),new(x+width,y+height-cut),
            new(x+width-cut,y+height),new(x,y+height)}, new Color[]{a,b,b,b,a});
        Line(x,y,x+width,y,GlassEdge);
    }

    bool GtOnboard=>angle==Chase.Onboard && carClass==CarClass.GT;
    bool FormulaOnboard=>angle==Chase.Onboard && carClass==CarClass.Formula;

    void Tower(float x,float y)
    {
        // The high GT mirror starts just below y=325 at full pitch and roll.
        // Keep all the timing rows above it without scaling down their labels.
        bool compact=GtOnboard;
        float width=Math.Min(298,Size.X*.5f-218);
        float r=x+width-14;
        Glass(x,y,width,36,.88f,.66f,0);
        Icon("mark",new(x+19,y+18),Accent,25);
        Label(track.DisplayTitle.ToUpperInvariant(),x+40,y+16,20,White,display,0,width-49);
        Line(x,y+36,x+width,y+36,Accent,2);
        y+=40;
        float lapHeight=compact?54:69, title=y+(compact?11:15), clock=y+(compact?36:43);
        Glass(x,y,width,lapHeight,.85f,.55f,0);
        Label($"LAP {race.Lap:00}",x+13,title,13,Soft,bold);
        Label(TimingStatusText,r,title,12,race.LapValid?White:CoastColor,bold,1,width-85);
        Register(new(x,y,width,lapHeight),null,TimingReasonText);
        Label(TimeLabel(race.LapTime),x+11,clock,compact?30:36,race.LapValid?White:CoastColor,display);
        var active=new Color(Accent,.9f);
        for(int i=0;i<3;i++)
        {
            float pos=r-i*8;
            DrawColoredPolygon(new Vector2[]{new(pos-5,clock-7),new(pos,clock-7),new(pos-9,clock+12),new(pos-14,clock+12)},
                new Color(active,.95f-.29f*i));
        }
        y+=lapHeight+2;
        float summary=compact?58:80, lastY=y+(compact?10:13), bestY=y+(compact?28:35);
        float divider=y+(compact?37:47), solo=y+(compact?47:63);
        Glass(x,y,width,summary,.72f,.55f,0);
        void Row(float by,string name,float time,int driver,TimingResult result)
        {
            Label(name,x+12,by,12,Soft);
            if(result!=TimingResult.None) Label(ResultTag(result),x+54,by,11,ResultInk(result),bold);
            Label(driver switch {1=>"AI",2=>"YOU",3=>"ASSISTED",_=>""},r-91,by,11,
                driver==1?AiPaint:driver==2?HumanPaint:Soft,bold,1);
            Label(TimeLabel(time),r,by,14,time>0?ResultInk(result):Soft,bold,1);
        }
        Row(lastY,"Last",race.LastLap,lastDriver,timingResults[0]);
        if(changingWeather)
        {
            Label(schedule==null?"Rain   /   Track water":"Next · "+NextSkyLabel,x+12,bestY,12,Soft,medium,0,width-129);
            Label($"{race.Rainfall:P0}   /   {race.TrackWetness:P0}",r,bestY,13,White,bold,1);
        }
        else Row(bestY,width<280?"Best":"Session best",race.BestLap,fastestDriver,TimingResult.None);
        Line(x+10,divider,r,divider,GlassEdge);
        var you=times.ByOwner?[2];
        var ai=times.ByOwner?[1];
        void Personal(float left,float right,string name,Color colour,float best,SessionComparison.Driver driver)
        {
            Label(name,left,solo,11,colour,bold);
            bool unofficial=best==0 && driver.Observed[0]>0;
            Label(best>0?TimeLabel(best):unofficial?TimeLabel(driver.Observed[0])+"*":"—",right,solo,
                width<280?12:13,unofficial?CoastColor:White,bold,1);
        }
        Personal(x+10,x+width/2-7,"YOU",HumanPaint,you?[0]??0,sessionTimes.You);
        Personal(x+width/2+7,r,"AI",AiPaint,ai?[0]??0,sessionTimes.AI);
        Register(new(x,divider,width,y+summary-divider),null,"Best solo laps. * Untimed session result. Pause to compare.");
        y+=summary+2;
        int shown=race.Sector-1;
        bool ticking=race.SectorStatus!=SplitStatus.Empty;
        var tint=SectorColours[shown];
        Glass(x,y,width,37,.9f,.79f,0);
        if(ticking)
        {
            float start=shown==0?0:guide!.Sectors[shown-1];
            float stop=shown==2?layout.Length:guide!.Sectors[shown];
            float pct=Math.Clamp((race.Progress-start)/Math.Max(stop-start,1),0,1);
            Box(new(x,y+34,width*pct,3),tint);
            string state=race.SectorStatus switch { SplitStatus.Partial=>"PARTIAL", SplitStatus.Invalid=>"UNTIMED", _=>"LIVE" };
            Dot(new(x+14,y+17),3.5f,tint);
            Label($"S{shown+1}   {state}",x+24,y+17,13,tint,bold);
            Label(TimeLabel(race.SectorTime),r,y+16,24,White,display,1);
        }
        else Label(race.Phase=="SERVICE"?"TYRE SERVICE":"TIMING FROM PIT EXIT",x+13,y+17,12,Soft,bold);
        y+=39;
        float table=compact?102:126;
        Glass(x,y,width,table,.86f,.69f);
        float col=(width-64)/3;
        Label("BEST",x+10,y+14,11,Soft,bold);
        Label("LATEST",r-2*col,y+14,11,Soft,bold,1);
        Label("YOU",r-col,y+14,11,HumanPaint,bold,1);
        Label("AI",r,y+14,11,AiPaint,bold,1);
        for(int i=0;i<3;i++)
        {
            float by=y+(compact?35+24*i:40+31*i);
            float half=compact?12:14;
            if(ticking && i==shown) Box(new(x,by-half,width,2*half),new Color(SectorColours[i],.14f));
            var status=race.LatestStatus[i];
            Box(new(x+9,by-10,27,20),SectorColours[i],3);
            Label("S"+(i+1),x+22,by,12,Shade,bold,.5f);
            string tag=status switch {
                SplitStatus.Partial=>"PIT", SplitStatus.Practice=>"PRAC",
                SplitStatus.Provisional=>"LAP", SplitStatus.Invalid=>"INV", _=>"" };
            var result=VisibleResult(status,timingResults[i+1],changingWeather || mixedWeatherSector && i==shown);
            if(result!=TimingResult.None) tag=ResultTag(result);
            var ink=status==SplitStatus.Invalid?CoastColor:ResultInk(result);
            Label(tag,x+39,by,9,ink,bold);
            float last=race.LatestSectors[i], human=you?[i+1]??0, robot=ai?[i+1]??0;
            Label(SplitLabel(last),r-2*col,by,13,ink,bold,1);
            void Best(float right,float own,float other,Color tint,SessionComparison.Driver driver)
            {
                if(own<=0)
                {
                    var fallback=SessionCell(driver,i+1);
                    Label(SplitLabel(fallback.time)+fallback.mark,right,by,13,
                        Soft,bold,1);
                    return;
                }
                bool leads=own>0 && other>0 && ClockMs(own)<ClockMs(other);
                if(leads) Box(new(right-col+5,by-11,col,22),new Color(tint,.16f),4);
                Label(SplitLabel(own),right,by,14,leads?tint:White,bold,1);
            }
            Best(r-col,human,robot,HumanPaint,sessionTimes.You);
            Best(r,robot,human,AiPaint,sessionTimes.AI);
        }
        Register(new(x,y-39,width,table+39),null,"TOP session best · PB personal best · + slower · = tied · † clean sector · * untimed");
    }

    static TimingResult VisibleResult(SplitStatus status,TimingResult result,bool untimed)=>
        !untimed && status is SplitStatus.Valid or SplitStatus.Provisional ? result : TimingResult.None;

    static readonly Color[] SectorColours = [new("58d8ff"),new("ff995f"),new("e1e9f2")];
    readonly Vector2[][] sectorPaths = new Vector2[3][];
    V raceMapOrigin;
    float raceMapScale;
    Vector2 MapPoint(V p) => Screen(p-raceMapOrigin)*raceMapScale;
    void BuildRaceMap()
    {
        var (lo,hi)=Bounds(layout);
        raceMapOrigin=(hi+lo)/2;
        raceMapScale=Math.Min(181/Math.Max(hi.X-lo.X,1),123/Math.Max(hi.Y-lo.Y,1));
        for (int i=0;i<3;i++)
        {
            float start=i==0?0:guide!.Sectors[i-1];
            float end=i==2?layout.Length:guide!.Sectors[i];
            int count=Math.Clamp((int)Math.Ceiling((end-start)/4),24,270);
            var positions=sectorPaths[i]=new Vector2[count+1];
            for(int j=0;j<=count;j++)
                positions[j]=MapPoint(OnLap(layout.StartDistance+Mathf.Lerp(start,end,(float)j/count)));
        }
    }

    void Locator()
    {
        // Both orthogonal maps use the same gate-anchored cached geometry.
        bool small=angle!=Chase.Circuit;
        float scale=small?1:Size.Y/camera.Size/raceMapScale;
        var origin=small?new Vector2(Size.X-128,150):camera.UnprojectPosition(World(raceMapOrigin));
        DrawSetTransform(origin,0,Vector2.One*scale);
        foreach (var line in sectorPaths) DrawPolyline(line,new Color(Shade,.72f),(small?7:5.7f)/scale,true);
        for (int i=0;i<3;i++)
            DrawPolyline(sectorPaths[i],SectorColours[i],(small?3.5f:3f)/scale,true);
        DrawSetTransform(Vector2.Zero);
        for(int i=0;i<3;i++)
        {
            var pos=origin+sectorPaths[i][0]*scale;
            Dot(pos,4.7f,Shade); Dot(pos,2.7f,White);
        }
        var cue=TeachingStatus();
        if(cue.State!=TeachingState.Hidden && (uint)cue.Knot<(uint)apexDistance.Length)
        {
            var turn=origin+MapPoint(OnLap(apexDistance[cue.Knot]))*scale;
            Color tint=cue.State switch {TeachingState.Learned=>GoColor,TeachingState.Trying or TeachingState.Adopted=>AiPaint,_=>HumanPaint};
            DrawArc(turn,11,0,Mathf.Tau,32,Shade,5,true);
            DrawArc(turn,11,0,Mathf.Tau,32,tint,2.5f,true);
        }
        var p=origin+MapPoint(race.Position)*scale;
        Dot(p,9,new Color(Shade,.78f));
        Dot(p,7.3f,White); Dot(p,5.4f,Accent);
    }
    const float WheelClearance=122;
    void Dash(float cx,float y)
    {
        // Keep the wheel lights clear in cabins. The Formula roll-hoop
        // camera instead needs the central dash between the two mirrors.
        bool onboard=angle==Chase.Onboard && carClass!=CarClass.Formula;
        float dial=onboard?cx-WheelClearance-57:cx;
        var c=new Vector2(dial,y);
        float left=onboard?208:214;
        for(int sign=-1;sign<=(onboard?-1:1);sign+=2)
        {
            Vector2 Point(float dx,float dy)=>c+new Vector2(sign*dx,dy);
            Color inboard=new(Shade,.81f),edge=new(Shade,.42f);
            var vertices=new Vector2[]{Point(35,-32),Point(left,-32),Point(left-12,32),Point(35,32)};
            DrawPolygon(vertices,new Color[]{inboard,edge,edge,inboard});
            DrawLine(vertices[0],vertices[1],GlassEdge,1,true);
        }
        Label(Number(race.Speed*3.6f,"0"),dial-119,y-4,46,White,display,1);
        Label("km/h",dial-108,y+8,15,Soft,bold);
        Dot(c,57,new Color(Shade,.78f));
        DrawArc(c,57,-Mathf.Pi,Mathf.Pi,96,GlassEdge,1,true);
        for(int i=0;i<29;i++)
        {
            float a=Mathf.DegToRad(142+256*i/28f);
            Color color=i<17?GoColor:i<24?CoastColor:SlowColor;
            var u=new Vector2(MathF.Cos(a),MathF.Sin(a));
            DrawLine(c+u*42,c+u*51,race.Rpm*29>i?color:new Color(White,.17f),4.4f,true);
        }
        Label(race.Gear<0?"R":race.Gear.ToString(),dial-1,y-6,52,White,display,.5f);
        Label("GEAR",dial,y+29,10,Soft,bold,.5f);
        float pedal=onboard?cx+WheelClearance+16:cx+70;
        float width=onboard?115:70;
        if(onboard) Glass(cx+WheelClearance,y-32,196,64,.81f,.52f);
        void Pedal(float by,string title,float ratio,Color color)
        {
            Label(title,pedal,by,11,White,bold);
            Box(new(pedal+49,by-4,width,8),new Color(White,.19f));
            if(ratio>.01f) Box(new(pedal+49,by-4,width*ratio,8),color);
        }
        Pedal(y-11,race.TractionLimited?"TC":"GAS",race.Throttle,GoColor);
        Pedal(y+11,race.BrakeLimited?"ABS":"BRAKE",race.Brake,SlowColor);
    }
    void Instruments(float w,float y)
    {
        const float left=24;
        float right=w-left;
        var tyres=race.Tyres;
        string surface=tyres.Gravel>0?"Gravel":tyres.Grass>0?"Grass":tyres.Kerb>0?"Kerb":
            race.Surface==Surface.WhiteLine?"White line":race.Surface.ToString();
        Glass(left,y,218,108,.76f,.47f);
        Box(new(left,y,3,25),Accent);
        string driverLabel=!race.AutoDrive?"MANUAL":race.Order switch {
            PaceOrder.Push=>"AI  /  PUSH", PaceOrder.Conserve=>"AI  /  SAVE",
            PaceOrder.Qualifying=>race.QualifyingQueued?"AI  /  Q NEXT":"AI  /  QUALI", _=>"AI DRIVER" };
        Label(driverLabel,left+13,y+15,12,White,bold);
        Label(race.DriverStatus,left+204,y+15,11,White,bold,1);
        Line(left+12,y+30,left+204,y+30,GlassEdge);
        Label(race.AutoDrive?"Learned pace":"Grip surface",left+13,y+46,13,Soft);
        Label(race.AutoDrive?Number(race.LearnedPace*100,"+0.0;-0.0;0.0")+"%":surface,left+204,y+46,13,White,bold,1);
        Label(race.AutoDrive?"Planned speed":"Run plan",left+13,y+69,13,Soft);
        Label(race.AutoDrive?Number(race.TargetSpeed*3.6f,"0")+" km/h":PlanNames[(int)program],left+204,y+69,13,White,bold,1);
        if (race.AutoDrive)
        {
            Label("Confidence",left+13,y+91,13,Soft);
            Box(new(left+103,y+89,52,4),GlassEdge,2);
            if(race.Learned>.01f) Box(new(left+103,y+89,52*race.Learned,4),GoColor,2);
            Label(Number(race.Learned*100,"0")+"%",left+204,y+91,13,White,bold,1);
            Register(new(left,y+82,218,26),null,"How well the AI knows this layout. Clean sections build confidence as you drive.");
            Register(new(left,y+31,218,26),null,"Average speed adjustment across the lap. Slip and line errors reduce it.");
            Register(new(left,y+57,218,28),null,"Speed the AI aims for here, including braking for the next turn.");
        }
        else
        {
            // A later track limits error voids lap timing, not a clean corner.
            string blocked=TeachingBlock;
            if(blocked.Length>0)
            {
                Label("AI coach",left+13,y+91,13,Soft);
                Label(blocked,left+204,y+91,13,race.PitRequested?CoastColor:White,bold,1);
            }
            else if(coach is {Demonstrating:>=0} active)
            {
                Label("AI coach",left+13,y+91,13,Soft);
                Label($"Recording T{layout.TurnNumber(active.Demonstrating)}",left+204,y+91,13,HumanPaint,bold,1);
            }
            else if(coach?.Lesson(latestLearned) is {Active:true} lesson)
            {
                Label($"T{layout.TurnNumber(latestLearned)} learned",left+13,y+91,13,GoColor,bold);
                Label(lesson.ExitVerified?"−"+Number(lesson.VerifiedLapGain,"0.000")+" s lap":
                    "−"+Number(lesson.Gain,"0.000")+" s vs AI",left+204,y+91,13,White,bold,1);
            }
            else
            {
                string split=coach?.LastSplit??"";
                Label(split.Length>0?"Last turn":"AI coach",left+13,y+91,13,Soft);
                Label(split.Length>0?split:"Ready to learn",left+204,y+91,13,White,bold,1);
            }
        }
        bool truck=carClass==CarClass.Truck;
        if(truck) y-=22;
        DrawTyreReadings(right,TyreBottom(Size.Y));
        Glass(right-208,y,208,truck?130:108,.47f,.77f);
        Label(CurrentModel.ToUpperInvariant(),right-195,y+14,16,White,display);
        Label((race.Wetness>0 || changingWeather) && race.Surface==Surface.Asphalt?$"WATER {race.LocalWetness:P0}":surface.ToUpperInvariant(),
            right-14,y+15,11,White,bold,1);
        Line(right-195,y+30,right-14,y+30,GlassEdge);
        void Detail(float x,string label,string value,bool warn)
        {
            Label(label,x,y+46,10,Soft,bold,.5f);
            Label(value,x,y+66,15,warn?CoastColor:White,bold,.5f);
        }
        var badge=new Vector2(right-193,y+56);
        Dot(badge,13,Shade);
        DrawArc(badge,10.5f,0,Mathf.Tau,32,RaceCar.SidewallInk(race.Compound),2.5f,true);
        Label(CompoundCode(race.Compound),badge.X,badge.Y,12,White,bold,.5f);
        Detail(right-155,"TYRES",Number(race.TyreTemp,"0")+" °C",race.WindowTemp>112);
        Detail(right-100,"WEAR",Number(race.Wear*100,"0.0")+"%",race.Wear>.7f);
        Detail(right-39,race.FixedConsumables?"FIXED":"FUEL",Number(race.Fuel*100,"0")+"%",!race.FixedConsumables && race.Fuel<.12f);
        Line(right-195,y+80,right-14,y+80,GlassEdge);
        if(truck)
        {
            Label($"BRAKES  {race.BrakeTemperature:F0} °C",right-195,y+93,11,race.BrakeHot?CoastColor:White,bold);
            string spray=race.ServiceRemaining>0?"REFILL":race.Spraying?"JET ON":"SPRAY";
            Label($"{spray}  {MathF.Ceiling(race.SprayWater):F0} L",right-14,y+93,11,
                race.SprayLow?CoastColor:race.Spraying?GoColor:White,bold,1);
            y+=22;
            Line(right-195,y+80,right-14,y+80,GlassEdge);
        }
        Label($"TRACK  {trackTempC:F0} °C",right-195,y+94,11,White,bold);
        Label(SkyLabel.ToUpperInvariant(),right-14,y+94,11,Soft,bold,1,100);
    }

    static string CompoundCode(TyreCompound compound)=>compound switch
    {
        TyreCompound.Soft=>"S", TyreCompound.Medium=>"M", TyreCompound.Hard=>"H",
        TyreCompound.Intermediate=>"I", TyreCompound.Wet=>"W", TyreCompound.Standard=>"ST",
        _=>"?"
    };
}
