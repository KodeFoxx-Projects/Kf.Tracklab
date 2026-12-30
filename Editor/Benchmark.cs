using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class Studio
{
    const ulong WarmupUs=1_000_000, ShotUs=3_800_000, SampleUs=3*ShotUs;
    // Interactive runs share one wall clock across scene setup, warm-up,
    // weather changes and all samples. Reserve the final eight seconds for teardown.
    const ulong BenchmarkBudgetUs=52_000_000;
    ulong benchmarkStarted;
    bool BenchmarkExpired=>Time.GetTicksUsec()-benchmarkStarted>=BenchmarkBudgetUs;
    readonly List<ulong> benchmarkTimes=new(1536);
    bool benchmarking;
    int benchmarkFrame, benchmarkSlow;
    ulong benchmarkLast, benchmarkWarmup, benchmarkTime, benchmarkRefresh;
    Vector2I benchmarkSize;
    float menuOrbit;
    string benchmarkRate="";

    void StartBenchmark()
    {
        if(benchmarking || !home || opening<Sting || displayCar==null) return;
        benchmarkStarted=Time.GetTicksUsec();
        benchmarking=true;
        benchmarkTimes.Clear();
        benchmarkFrame=Engine.GetFramesDrawn();
        benchmarkSlow=0;
        benchmarkLast=benchmarkTime=benchmarkRefresh=0;
        benchmarkWarmup=WarmupUs;
        benchmarkRate="";
        var window=GetWindow();
        benchmarkSize=window.Size;
        window.FocusExited+=PauseBenchmark;
        window.FocusEntered+=PauseBenchmark;
        menuOrbit=orbitTime;
        targets.Clear();
        BenchmarkCamera();
        QueueRedraw();
    }

    // A minimised window may suspend processing entirely. Drop the
    // interval crossing either focus event, even if no tick saw it.
    void PauseBenchmark()
    {
        if(benchmarkLast!=0) QueueRedraw();
        benchmarkLast=0;
    }

    void TickBenchmark(float dt)
    {
        if(!benchmarking) return;
        if(BenchmarkExpired || GetWindow().Size!=benchmarkSize || !home || displayCar==null)
        {
            CancelBenchmark();
            return;
        }
        if(!focused || !DisplayServer.WindowCanDraw())
        {
            PauseBenchmark();
            return;
        }
        // A process tick can happen without drawing. Measure intervals
        // between rendered frames with the uncapped monotonic clock.
        int frame=Engine.GetFramesDrawn();
        if(frame==benchmarkFrame) return;
        benchmarkFrame=frame;
        ulong now=Time.GetTicksUsec(), delta=benchmarkLast==0 ? 0 : now-benchmarkLast;
        benchmarkLast=now;
        if(benchmarkWarmup>0) benchmarkWarmup-=Math.Min(benchmarkWarmup,delta);
        else if(delta>0)
        {
            benchmarkTimes.Add(delta);
            benchmarkTime+=delta;
            if(delta>=50_000) benchmarkSlow++;
            double fps=MeasuredFps(benchmarkTimes.Count,benchmarkTime);
            if(benchmarkTime>=SampleUs)
            {
                benchmarkTimes.Sort();
                int rank=(benchmarkTimes.Count*95+99)/100;
                EndBenchmark(fps,FrameMilliseconds(benchmarkTimes[rank-1]),benchmarkSlow);
                return;
            }
            if(benchmarkTime>=benchmarkRefresh)
            {
                benchmarkRefresh=benchmarkTime+250_000;
                benchmarkRate=Number((float)fps,"0.0")+" FPS";
            }
        }
        BenchmarkCamera();
        QueueRedraw();
    }

    // Move only the lens. The showroom car, track, sunlight, depth of
    // field and flares use the same scene and settings as the live menu.
    void BenchmarkCamera()
    {
        orbitTime=benchmarkTime*.000001f;
        float u=Mathf.SmoothStep(0,1,(benchmarkTime%ShotUs)/(float)ShotUs);
        var (size,widen)=carClass switch {
            CarClass.MonsterTruck=>(1.7f,7f),
            CarClass.StadiumTruck=>(1.19f,2f),
            CarClass.Truck=>(1.42f,7f),
            _=>(1f,0f)
        };
        var side=SurfaceMap.Right(front);
        var centre=displayCar!.Position;
        var aim=centre+Vector3.Up*(carClass switch {
            CarClass.MonsterTruck=>1.25f, CarClass.StadiumTruck=>.96f,
            CarClass.Truck=>1.03f, CarClass.ClioCup=>.73f, CarClass.M2CS or CarClass.FunCup=>.69f,
            CarClass.GT=>.59f, _=>.48f
        });
        float along, across, height, fov;
        if(benchmarkTime<ShotUs)
        {
            along=-21+37*u;
            across=17-7*u;
            height=39-20*u;
            fov=48-11*u;
        }
        else if(benchmarkTime<2*ShotUs)
        {
            along=(10-4*u)*size;
            across=4.8f-8.5f*u;
            height=(1.03f+.86f*u)*size;
            fov=34+9*u;
        }
        else
        {
            along=(-3.5f-12*u)*size;
            across=-5.8f+4*u;
            height=(2.7f+2.6f*u)*size;
            fov=48-21*u;
        }
        var spot=anchor+front*along+side*across;
        var eye=World(spot,Math.Max(centre.Y,world.HeightAt(spot))+height);
        // Leave the bottom edge clear for the progress overlay, including
        // the taller cab and any narrow, vertically stretched windows.
        fov+=widen;
        float fit=Math.Max(1,1.35f*Size.Y/Math.Max(1,Size.X));
        camera.SetPerspective(Mathf.RadToDeg(2*MathF.Atan(MathF.Tan(Mathf.DegToRad(fov*.5f))*fit)),.17f,4100);
        camera.LookAtFromPosition(eye,aim);
    }

    void DrawBenchmark()
    {
        const float width=566;
        float x=(Size.X-width)/2, y=Size.Y-101;
        FloatBox(new Rect2(x,y,width,88));
        Label("Graphics benchmark",x+20,y+23,17,Text,bold);
        Label("Esc   Cancel",x+width-20,y+23,13,Dim,medium,1);
        string shot=benchmarkWarmup>0 ? "Warming up" : benchmarkTime<ShotUs ? "1 / 3    Flyover" :
            benchmarkTime<2*ShotUs ? "2 / 3    Low pass" : "3 / 3    Rear tracking";
        Label(focused ? shot : "Paused",x+20,y+49,14,Dim);
        Label(benchmarkRate,x+width-20,y+49,15,Accent,bold,1);
        float progress=(WarmupUs-benchmarkWarmup+benchmarkTime)/(float)(WarmupUs+SampleUs);
        Box(new Rect2(x+20,y+67,width-40,4),Divider);
        Box(new Rect2(x+20,y+67,(width-40)*progress,4),Accent);
    }

    void CancelBenchmark() => EndBenchmark(0,0,0);

    void EndBenchmark(double fps,float p95Ms,int slowFrames)
    {
        if(!benchmarking) return;
        benchmarking=false;
        var window=GetWindow();
        window.FocusExited-=PauseBenchmark;
        window.FocusEntered-=PauseBenchmark;
        orbitTime=menuOrbit;
        if(home && displayCar!=null) WelcomeCamera();
        FinishBenchmark(fps,p95Ms,slowFrames);
        QueueRedraw();
    }
}
