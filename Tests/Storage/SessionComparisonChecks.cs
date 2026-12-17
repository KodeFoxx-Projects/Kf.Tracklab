using System.Text.Json;
using TrackLab;

static class SessionComparisonChecks
{
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception("Session comparison: " + scenario);
    }

    public static void Run()
    {
        LapReviewChecks.Run();
        var comparison = new SessionComparison();
        var you = comparison.You;
        var ai = comparison.AI;
        List<TracePoint> points = [];
        List<LapResult> laps = [];
        void Drive(bool auto, int count, bool clean = true, float? limit = null)
        {
            for (int i = 0; i < count; i++)
            {
                comparison.Step(auto,clean);
                var p = new TracePoint { Lap=laps.Count+1, Tick=(points.Count+1)*12, AI=auto, X=i,
                    Gas=i%2, Brake=(i+1)%2, Speed=i+10, LimitAt=i==0?limit:null };
                comparison.Sample(p);
                points.Add(p);
            }
        }
        void Finish(int owners, bool valid, float s1, float s2, float s3)
        {
            int lap = laps.Count+1;
            string driver = owners switch { 1=>"AI", 2=>"Manual", _=>"Assisted" };
            float time = valid ? s1+s2+s3 : 0;
            laps.Add(new(lap,driver,time,valid,s1,s2,s3){Timing=comparison.Timing});
            comparison.Finish(owners,lap,valid,true,valid ? time : 99);
        }

        Drive(true,10);
        comparison.Split(0,1,true,true);
        Drive(false,4);
        comparison.Step(true,true);
        Drive(false,6);
        comparison.Pause();
        Check(ai.Partial && ai.Trace.Length==10 && you.Partial && you.Trace.Length==6,
            "pause keeps both traces and splits a handover shorter than one sample");
        comparison.Split(1,1,true,true);
        Drive(false,10);
        comparison.Split(2,1,true,true);
        Finish(3,true,1,1,1);
        Check(ai.Clean.SequenceEqual([0,1,0,0]) && you.Clean.SequenceEqual([0,0,0,1]) &&
            ai.Best.All(t=>t==0) && you.Best.All(t=>t==0), "mixed sector and assisted lap excluded");

        Drive(false,10);
        comparison.Split(0,1,true,true);
        Drive(false,8,false,123.45f);
        comparison.Split(1,.8f,true,true);
        Drive(false,12);
        comparison.Split(2,1.2f,true,true);
        Finish(2,false,1,.8f,1.2f);
        Check(you.Observed.SequenceEqual([3,1,.8f,1]) && you.Clean.SequenceEqual([0,1,0,1]) &&
            you.Best.All(t=>t==0) && !you.Partial && you.TraceLap==2 && you.Trace.Length==30,
            "a mistake in S2 leaves other clean sectors available without certifying a lap");
        Check(you.TopSpeed==21 && you.AverageGas==.5f && you.AverageBrake==.5f, "trace statistics");
        Check(comparison.LimitAt==123.45f && comparison.Incident.TraceLap==2 &&
            comparison.Incident.Trace.Length==30, "first crossing kept separately from selected lap");

        for (int i=0;i<3;i++)
        {
            Drive(false,12);
            comparison.Split(i,1.2f,true,true);
        }
        Finish(2,true,1.2f,1.2f,1.2f);
        Check(you.Best[0]>3.5f && you.Best[2]==1.2f && you.TraceLap==3 && you.Trace.Length==36 &&
            you.Observed[0]==3, "official lap takes precedence over a faster invalid lap");

        var info = new RunInfo("run","layout","Track","GT","Push","2026","0.3");
        var run = new RunDetails(info,points.ToArray(),laps.ToArray(),[]);
        var restored = SessionComparison.FromHistory(JsonSerializer.Deserialize<RunDetails>(JsonSerializer.Serialize(run))!);
        Check(restored.You.Best.SequenceEqual(you.Best) && restored.You.Clean.SequenceEqual(you.Clean) &&
            restored.AI.Clean.SequenceEqual(ai.Clean) && restored.You.Trace.SequenceEqual(you.Trace),
            "saved gates and selected telemetry survive reload");
        Check(restored.LimitAt==123.45f && restored.Incident.TraceLap==2 && restored.You.TraceLap==3 &&
            restored.Incident.Trace.SequenceEqual(comparison.Incident.Trace),"review a penalty after a valid record");
        var noEvent=SessionComparison.FromHistory(run with { Samples=run.Samples.Select(p=>p with
            { LimitAt=null,WithinTrackLimits=false }).ToArray() });
        Check(noEvent.LimitAt==null, "never infer an invalidation from sparse samples");
        var late = run with {
            Samples=run.Samples.Select(p=>p with { LimitAt=null }).ToArray(),
            Laps=run.Laps.Select(l=>l.Number==2 ? l with { FinishLimit=3999.95f } : l).ToArray()
        };
        var seam=SessionComparison.FromHistory(JsonSerializer.Deserialize<RunDetails>(JsonSerializer.Serialize(late))!);
        Check(seam.LimitAt==3999.95f && seam.Incident.TraceLap==2 && seam.You.TraceLap==3,
            "a penalty after the final sample stays on its own lap");
        var firstTick = late.Samples.First(p=>p.Lap==3).Tick;
        var nextLap=SessionComparison.FromHistory(late with {
            Samples=late.Samples.Select(p=>p.Tick==firstTick ? p with { LimitAt=.1f } : p).ToArray(),
            Laps=late.Laps.Take(2).ToArray()
        });
        Check(nextLap.LimitAt==.1f && nextLap.Incident.TraceLap==3,
            "a penalty just past the stripe appears on the new lap");
        var older = SessionComparison.FromHistory(run with { Laps=laps.Take(2).Select(l=>l with {Timing=null}).ToArray() });
        Check(older.You.Observed.SequenceEqual([3,1,.8f,1.2f]) && older.You.Clean.All(t=>t==0) &&
            older.AI.Observed.All(t=>t==0), "legacy invalid lap and mixed sector are never certified");
        var damaged = SessionComparison.FromHistory(run with { Samples=run.Samples.Where((p,i)=>i!=70).ToArray() });
        Check(damaged.You.Best.SequenceEqual(you.Best) && damaged.You.Trace.Length==0,
            "a missing sample cannot bridge a gap or change gate timing");
        var mismatched = SessionComparison.FromHistory(run with {
            Samples = run.Samples.Select(p=>p.Lap==3 ? p with { AI=true } : p).ToArray() });
        Check(mismatched.You.Trace.Length==0, "never plot the other driver's telemetry as yours");

        comparison = new SessionComparison();
        comparison.Step(true,true);
        comparison.Split(0,2,false,false);
        comparison.ResetLap();
        for (int i=0;i<3;i++)
        {
            comparison.Step(true,true);
            comparison.Split(i,10,true,true);
        }
        comparison.Finish(1,1,true,true,30);
        Check(comparison.AI.Best.SequenceEqual([30,10,10,10]) && comparison.AI.Trace.Length==0 &&
            comparison.AI.Observed[1]==10, "timing without recording and no pit-exit split");
        Console.WriteLine("Session comparison passed for handovers, penalties, partial traces and saved runs.");
    }
}
