using TrackLab;

static class LapReviewChecks
{
    static void Check(bool ok,string message)
    {
        if(!ok) throw new Exception("Lap review: "+message);
    }

    public static void Run()
    {
        WeatherPractice();
        foreach(var venue in new[]{"Highbank Oval","Circuit Zolder","Briarfall Park"})
            CompareStints(Examples.All().Single(c=>c.Name==venue));
        var browser=new LapReview();
        TracePoint Point(int lap,int n,float speed)=>new() {Lap=lap,AI=lap==6,Tick=12*n,
            X=9*n,Metres=9*n,Speed=speed/3.6f,LapSeconds=.1f*n+(lap==6?.01f:0),Compound="Soft"};
        void Lap(int lap,float first,float second,string driver,float duration)
        {
            browser.Sample(Point(lap,0,first));
            browser.Sample(Point(lap,1,second));
            browser.Add(new(lap,driver,0,false,8,9,duration-17){Status=driver=="Assisted"?"Shared":"Untimed"});
        }
        Lap(4,340.45f,343.94f,"Manual",26.950f);
        Lap(5,342,342,"Assisted",24);
        Lap(6,338.30f,338.44f,"AI",27.615f);
        browser.EnsureSelection();
        Check(browser.Left?.Lap.Number==4 && browser.Right?.Lap.Number==6 && browser.Rows[1].Driver=="Shared" &&
            !browser.Left.Lap.Valid && Math.Abs(browser.Left.Time(0)-26.95f)<.001f,"Highbank pair, shared lap and practice gates");
        var weather=LapReview.FromHistory(new(new RunInfo{Plan="Changing weather · Practice"},[],[
            new(4,"Manual",0,false,9.419f,8.545f,8.984f),
            new(5,"Assisted",0,false,9,8,9),
            new(6,"AI",0,false,9.694f,8.679f,9.240f)],[]),new());
        Check(weather.Left?.Status=="Weather" && weather.Right?.Status=="Weather" &&
            Math.Abs(weather.Right.Time(0)-weather.Left.Time(0)-.665f)<.001f &&
            Math.Abs(weather.Right.Time(3)-weather.Left.Time(3)-.256f)<.001f,
            "legacy Sunshine schedule retains measured sectors without promoting the shared lap");
        LapPlot View(LapChannel channel,bool full=false)=>new(browser.Left,browser.Right,channel,full);
        var speed=View(LapChannel.Speed);
        Check(speed.Measure(false,1,7) is {Verified:false} measured &&
            Math.Abs(measured.Time-1f/15)<.0001f && Math.Abs(measured.Distance-6)<.0001f &&
            speed.Measure(true,1,12)==null,"clip both ends of a selected interval, never extrapolate");
        var partial=Enumerable.Range(0,6).Select(i=>Point(4,i,300) with {WithinTrackLimits=true}).ToArray();
        LapPlot InspectRange()=>new(new(1,browser.Left!.Lap,partial),null,LapChannel.Speed,false);
        partial[2]=partial[2] with {LimitAt=16};
        Check(InspectRange().Measure(false,3,35)==null && InspectRange().Measure(false,19,40) is {Verified:true},
            "only a local cut disqualifies a range");
        partial[2]=partial[2] with {LimitAt=null,AI=true};
        Check(InspectRange().Measure(false,3,35)==null,"no range time across a handover");
        partial[2]=partial[2] with {AI=false,BreakBefore=true};
        Check(InspectRange().Measure(false,3,35)==null,"no range time across a gap");
        Check(speed.Min>330 && speed.Min<338.3f && speed.Max>343.94f && speed.Max-speed.Min>=6 &&
            View(LapChannel.Speed,true).Min==0,"detail scale includes both drivers, full scale starts at zero");
        Check(View(LapChannel.Brake).Message=="No brake input in recorded sections" && View(LapChannel.Brake).Lines.Count==2,
            "partial traces with complete gate times cannot establish a full lap without braking");
        var ovalA=Enumerable.Range(0,269).Select(n=>Point(4,n,343.1f) with {LapSeconds=.07f+n*.1f}).ToArray();
        var ovalB=Enumerable.Range(0,277).Select(n=>Point(6,n,338.4f)).ToArray();
        string Brakes(TracePoint[] a,TracePoint[] b)=>new LapPlot(new(1,browser.Left!.Lap,a),
            new(1,browser.Right!.Lap,b),LapChannel.Brake,false).Message;
        Check(Brakes(ovalA,ovalB)=="Neither driver braked" &&
            Brakes(ovalA[1..],ovalB)!="Neither driver braked" &&
            Brakes(ovalA,ovalB[..^2])!="Neither driver braked",
            "complete zero-brake Highbank traces and missing start or finish samples");
        Check(View(LapChannel.SpeedGap).Lines.Single().Start>2 &&
            Math.Abs(View(LapChannel.TimeGap).Lines.Single().End-.01f)<.001f,"aligned speed and elapsed-time gaps favour A");
        browser.Assign(true,1);
        browser.EnsureSelection();
        Check(browser.B==1 && browser.A==0,"only changing B retains A");
        browser.Swap();
        Check(browser.A==1 && browser.B==0,"swap");
        browser.NextStint();
        browser.Add(new(4,"Manual",0,false,8,0,0){Status="Current"},true);
        browser.Add(new(4,"Manual",0,false,8,9,0){Status="Current"},true);
        Check(browser.Rows.Count==4 && browser.Rows[3].Time(0)==0 && browser.Rows[3].Stint==2 &&
            browser.Rows[3].Time(2)==9,"current snapshots replace only the current row");
        browser.Add(new(4,"Manual",26,true,8,9,9));
        browser.Reset();
        Check(browser.Rows.Count==4 && browser.A==3 && browser.B==2 && View(LapChannel.Brake).Message!="Neither driver braked",
            "timed preferred, no fabricated input with recording off");

        TracePoint p=Point(6,0,338.33f),q=Point(6,1,338.34f);
        ReviewLap Row(params TracePoint[] data)=>new(1,new(6,"AI",28,true,8,9,11),data);
        var single=new LapPlot(Row(p,q),null,LapChannel.Speed,false);
        Check(single.Max-single.Min>=6 && single.Lines.Count==1,"sub-km/h variation does not fill the graph");
        var flat=new LapPlot(Row(p,q with {Speed=p.Speed}),null,LapChannel.Speed,false);
        Check(flat.Lines.Single().Start==flat.Lines.Single().End && flat.Message.StartsWith("Constant"),"constant-speed lap");
        foreach(var broken in new[]{q with {BreakBefore=true},q with {AI=false},q with {X=52},q with {Tick=36},q with {Metres=0}})
        {
            var gap=new LapPlot(Row(p,q),Row(p,broken),LapChannel.SpeedGap,false);
            Check(gap.Lines.Count==0 && gap.Message.Length>0,"handover, tow, missing tick or reverse breaks comparison");
        }
        var braking=new LapPlot(Row(p,q with {Brake=.98f,Speed=21}),Row(p,q),LapChannel.Brake,false);
        Check(braking.Lines[0].End>97 && braking.Max==100 && braking.Message=="","heavy braking and zero reference");
        var history=LapReview.FromHistory(new(default,[],[new(6,"AI",28,true,8,9,11)],[]),
            new(){[6]=new[]{p,q},[7]=new[]{p with {Lap=7}}});
        Check(history.Rows.Count==2 && history.Right?.Status=="Partial" && history.Left?.Driver=="AI",
            "one-driver history with unfinished lap");
        // The last five-second batch reached disk after a pit stop, but the
        // game closed before the new stint's first timing row was written.
        var interrupted=LapReview.FromHistory(new(default,[],[new(6,"AI",28,true,8,9,11){Stint=1}],[])
            {Verdicts=[new(1,6,3,"Retained"),new(2,7,3,"Observed"),new(2,8,3,"No samples")]},
            new(){[6]=new[]{p,q},[7]=new[]{p with {Lap=7,AI=false}}});
        Check(interrupted.Rows.Count==2 && interrupted.Rows[1] is {Stint:2,Status:"Partial",Lap.Valid:false} &&
            interrupted.Decision(interrupted.Rows[0],3)=="Retained" &&
            interrupted.Decision(interrupted.Rows[1],3)=="Observed",
            "recover a missing timing row's stint without awarding a lap or inventing a verdict-only row");
        var longRun=new LapReview();
        for(int i=0;i<1300;i++)
        {
            for(int j=0;j<100;j++) longRun.Sample(p with {Lap=i,Tick=j*12});
            longRun.Add(new(i,"AI",10,true,3,3,4));
            if(i==1) longRun.Reset();
        }
        Check(longRun.Rows.Count==1300 && longRun.Rows[0].Trace.Length==100 && longRun.Rows[20].Trace.IsEmpty &&
            longRun.Rows[20].Time(0)==10,"bounds live traces while preserving pins and all timings");
        Console.WriteLine("All-lap browser, distance deltas, Highbank and braking fixtures passed.");
    }

    // Sample all three real geometries from the timing stripe. This also
    // exercises the handover at a different location on each circuit.
    static void CompareStints(Circuit circuit)
    {
        var layout=Geometry.Build(circuit);
        var sectors=new RaceLine(circuit,layout).Sectors;
        var laps=new LapReview();
        float speed=circuit.Name=="Highbank Oval"?94:47;
        for(int lap=4;lap<=6;lap++)
        {
            float velocity=speed+(lap==4?.4f:0);
            int tick=0,index=0;
            for(float m=0;m<layout.Length;m+=velocity*.1f)
            {
                float d=(layout.StartDistance+m)%layout.Length;
                var road=layout.Road;
                if(d<road[index].Distance) index=0;
                while(index+2<road.Length && road[index+1].Distance<=d) index++;
                var a=road[index];
                var b=road[index+1];
                var p=System.Numerics.Vector2.Lerp(a.Position,b.Position,(d-a.Distance)/(b.Distance-a.Distance));
                laps.Sample(new TracePoint {Tick=tick,Lap=lap,AI=lap==6 || lap==5 && m>=sectors[0],
                    Metres=m,X=p.X,Y=p.Y,Speed=velocity,Compound="Soft",Rainfall=0,LocalWater=0,
                    WithinTrackLimits=true,LapSeconds=m/velocity});
                tick+=12;
            }
            laps.Add(new(lap,lap==4?"Manual":lap==5?"Assisted":"AI",0,false,
                sectors[0]/velocity,(sectors[1]-sectors[0])/velocity,(layout.Length-sectors[1])/velocity){Status="Weather"});
        }
        laps.EnsureSelection();
        Check(laps.Left?.Lap.Number==4 && laps.Right?.Lap.Number==6 && laps.Rows[1].Driver=="Shared" &&
            laps.Left.Time(0)<laps.Right.Time(0),circuit.Name+" clean pair and shared lap");
        LapPlot View()=>new(laps.Left,laps.Right,LapChannel.Speed,false,sectors,layout.Length);
        float from=sectors[0]-30,to=sectors[0]+30;
        Check(View().Measure(true,from,to) is {Verified:true},circuit.Name+" continuous AI sector boundary");
        laps.Assign(true,1);
        Check(View().Measure(true,from,to)==null,circuit.Name+" no bridge across handover");
        laps.Remember(new(1,4,7,"Observed"));
        laps.NextStint();
        laps.Add(new(4,"Manual",0,false,0,0,0){Status="Current"},true);
        laps.Remember(new(2,4,7,"Skipped"));
        laps.Assign(true,3);
        Check(laps.Decision(laps.Left,7)=="Observed" && laps.Decision(laps.Right,7)=="Skipped",
            circuit.Name+" repeated L4 belongs to two different stints");
        laps.Swap();
        Check(laps.Decision(laps.Right,7)=="Observed",circuit.Name+" verdict follows pinned row");
        Console.WriteLine(circuit.Name+" L4/L5/L6 selection, sector handover and stint verdicts passed.");
    }

    static void WeatherPractice()
    {
        var gates=new float[]{200,400};
        var info=new RunInfo{Plan="Changing weather · Practice",Sectors=gates,Length=600};
        // Even a stale valid flag/LastLap on a dry Sunshine schedule is review only.
        var lap=new LapResult(4,"Manual",21,true,9.419f,8.545f,8.984f)
            {Timing=new(true,new(2,false),new(2,true),new(2,true))};
        var saved=new RunDetails(info,[],[lap],[]);
        var review=LapReview.FromHistory(saved,new()).Left!;
        var times=SessionComparison.FromHistory(saved).You;
        Check(review.Status=="Weather" && !review.Lap.Valid && Math.Abs(review.Time(0)-26.948f)<.001f &&
            times.Best.All(t=>t==0) && Math.Abs(times.Observed[0]-26.948f)<.001f &&
            times.Clean[1]==0 && times.Clean[2]==8.545f,"weather observations cannot become official");
        var marked=saved with {Info=info with {Plan="Push"},Laps=[lap with {Status="Weather"}]};
        Check(SessionComparison.FromHistory(marked).You.Best.All(t=>t==0),"per-lap practice status excludes a stale valid flag");
        var legacy=review.Lap with {Timing=null};
        Check(new ReviewLap(1,legacy,default).Inspect(gates)[2].Label=="Observed","missing gate metadata never certifies a split");
        var shared=review.Lap with {Driver="Assisted",Timing=new(true,new(2,true),new(3,true),new(1,true))};
        var parts=new ReviewLap(1,shared,default).Inspect(gates);
        Check(parts[0].Compromised && parts[1].Label=="You · Clean" && parts[2].Compromised && parts[3].Label=="AI · Clean",
            "solo splits retain ownership on a shared weather lap");
        var points=Enumerable.Range(0,60).Select(i=>new TracePoint{Tick=i*12,Lap=4,X=10*i,Metres=10*i,
            Compound="Soft",Rainfall=0,LocalWater=0,TrackTempC=23,WithinTrackLimits=true}).ToArray();
        points[20]=points[20] with {LimitAt=199,Surface="Kerb"};
        var other=new ReviewLap(1,review.Lap with {FinishLimit=599},points);
        var evidence=other.Inspect(gates);
        Check(evidence[0].Compromised && evidence[1].Label=="Track limits" && evidence[2].Label=="Clean" &&
            evidence[3].Label=="Track limits","late sample uses incident distance, legal kerb stays clean and last-tick limit is retained");
        Check(other.WeatherAt(points[0])=="No rain" && other.WeatherAt(points[0] with {Rainfall=.8f})=="Heavy rain" &&
            other.Differences(other,points[0],points[0])=="" &&
            other.Differences(other,points[0],points[0] with {Compound="Wet",Rainfall=.4f,LocalWater=.2f,TrackTempC=22,FrontC=18,Wear=.1f,Fuel=.2f})
                =="Different compound, weather, surface water, track temp, tyre temp, wear, fuel","cursor mismatches explain observed gaps");
        var clean=lap with {Number=5,S1=9.9f,Timing=new(true,new(2,true),new(2,true),new(2,true))};
        var picks=LapReview.FromHistory(saved with {Laps=[lap,clean]},new());
        Check(picks.Left?.Lap.Number==5 && picks.Rows[0].Time(0)<picks.Left.Time(0),"prefer a clean observation over a shortcut");
        var corner=new TurnGate(2,300,50);
        string Issue(ReviewLap row)=>new LapPlot(row,other,LapChannel.Speed,false,gates,600).TurnIssues(corner).A;
        Check(Issue(other)=="","earlier and later unrelated cuts leave the measured turn available");
        points[24]=points[24] with {LimitAt=235};
        Check(Issue(other)=="Track limits on approach","off-track entry cannot support a quicker line");
        points[24]=points[24] with {LimitAt=null};
        points[42]=points[42] with {WithinTrackLimits=false};
        Check(Issue(other)=="Track limits on exit","dirty follow-through");
        points[42]=points[42] with {WithinTrackLimits=true,BreakBefore=true};
        Check(Issue(other)=="Handover on exit","no comparison across handover");
        points[42]=points[42] with {BreakBefore=false,Tick=24};
        Check(Issue(other)=="Trace gap on exit","dropped samples");
        points[31]=points[31] with {Surface="Pit"};
        Check(Issue(other)=="Pit in turn","pit route excluded");
        Console.WriteLine("Weather practice, gate ownership, condition mismatches and isolated corner incidents passed.");
    }
}
