using TrackLab;

static class LapReviewChecks
{
    static void Check(bool ok,string message)
    {
        if(!ok) throw new Exception("Lap review: "+message);
    }

    public static void Run()
    {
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
        Check(speed.Min>330 && speed.Min<338.3f && speed.Max>343.94f && speed.Max-speed.Min>=6 &&
            View(LapChannel.Speed,true).Min==0,"detail scale includes both drivers, full scale starts at zero");
        Check(View(LapChannel.Brake).Message=="Neither driver braked" && View(LapChannel.Brake).Lines.Count==2,
            "zero brake is flat, not missing");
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
}
