using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Isolated --smoke --grid-probe. Every combination gets a real in-world
    // model, an out lap, a timed lap, a TV pass and a rendered camera check.
    async Task VerifyGrid(Func<string,Task> capture,bool? lowPower=null)
    {
        int runs=0;
        var window=GetWindow();
        var output=window.Size;
        var seen=new HashSet<(CarClass,int)>();
        if(lowPower is bool low)
        {
            // Apply before Switch builds the static scenery for the first venue.
            if(low) SetPowerProfile(true);
            else SetQuality(2);
            GD.Print(FormattableString.Invariant(
                $"GRID_PROFILE build={BuildInfo.Id} renderer={RenderingServer.GetCurrentRenderingMethod()} output={output.X}x{output.Y} quality={QualityNames[quality]} scale={window.Scaling3DScale:F3} msaa={window.Msaa3D} economy={economyScenery} limit={renderLimit}"));
        }
        // A measured run also samples bodies beyond the eight circuit slots.
        int rounds=examples.Length,expectedRuns=0;
        for(int id=0;id<Garage.Cars;id++)
        {
            int visits=lowPower.HasValue?Math.Max(examples.Length,Garage.ModelCount(id)):examples.Length;
            rounds=Math.Max(rounds,visits);
            expectedRuns+=visits;
        }
        for(int round=0;round<rounds;round++)
        {
            int i=round%examples.Length;
            GD.Print($"GRID_STAGE switch {examples[i].Name}");
            Switch(examples[i].Copy());
            foreach(var kind in Enum.GetValues<CarClass>())
            {
                if(round>=examples.Length && round>=Garage.ModelCount((int)kind)) continue;
                GD.Print($"GRID_STAGE garage {track.Name} {kind}");
                int variant=(round+(int)kind)%Garage.ModelCount((int)kind);
                garage.SelectVariant((int)kind,variant);
                garage.SelectPattern((int)kind,(i+2*(int)kind)%6);
                femaleDriver=(runs&1)==0; femaleEngineer=(runs&2)==0;
                if(lowPower==null) SetQuality((i/2+(int)kind)%3);
                // PrepareRace already shows the selected car. Avoid building
                // the previous class first and replacing it in the same frame.
                if(carClass!=kind) SelectEstimateCar(kind);
                var previous=previewCar;
                ulong setup=lowPower.HasValue?Time.GetTicksUsec():0;
                PrepareRace();
                ulong garageUs=lowPower.HasValue?Time.GetTicksUsec()-setup:0;
                GD.Print($"GRID_STAGE launch {track.Name} {kind}");
                ulong launch=lowPower.HasValue?Time.GetTicksUsec():0;
                StartSession();
                ulong launchUs=0,firstDrawUs=0;
                if(lowPower.HasValue)
                {
                    launchUs=Time.GetTicksUsec()-launch;
                    UpdateLensFlares();
                    // This includes session setup and its first pit frame, not
                    // the accelerated qualifying lap or any image readback.
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    firstDrawUs=Time.GetTicksUsec()-launch;
                }
                if(previewCar==null || (previous!=null && previous!=previewCar) ||
                    previewCar.GetParent()!=showroom || !previewCar.IsVisibleInTree() ||
                    previewCar.Compound!=model.Compound || !previewCar.DriverHead.IsEqualApprox(model.DriverHead))
                    throw new InvalidOperationException($"Showroom preview mismatch at {track.Name} in {CurrentModel}");
                SetBroadcast((i+(int)kind)%4);
                GiveOrder(PaceOrder.Qualifying);
                CameraMode(Chase.Director);
                GD.Print($"GRID_STAGE drive {track.Name} {kind}");
                for(int j=0;j<120*690 && race.BestLap<=0 && !race.NeedsRecovery;j++)
                {
                    race.Step(StepTime,0,0,0);
                    if(race.SplitCount!=recordedGates) RecordSplit();
                }
                if(race.BestLap<=0 || race.Lap!=2 || race.Learned<.5f || race.Damage>0)
                    throw new InvalidOperationException($"Failed qualifying test at {track.Name} in {kind} · {race.Phase} {race.Lap}");
                SyncCapture();
                // Offset the grab across the edit to sample both stationary
                // passes and moving shots as well as different cars.
                int samples=75+87*(runs%9);
                for(int j=0;j<samples;j++)
                {
                    TickSession(1d/30);
                    if(!camera.GlobalTransform.IsFinite() || camera.IsPositionBehind(model.Position))
                        throw new InvalidOperationException($"Lost {CurrentModel} at {track.Name} · {tvShot}");
                }
                GD.Print($"GRID_STAGE capture {track.Name} {kind}");
                if(lowPower is bool economy)
                {
                    // The preceding loop advances up to 771 ticks without a draw.
                    // Report its first full display interval separately, then
                    // measure the fixed pose without advancing the simulation.
                    UpdateLensFlares();
                    var times=new ulong[20];
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    ulong transition=Time.GetTicksUsec();
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    ulong last=Time.GetTicksUsec();
                    ulong transitionUs=last-transition;
                    for(int n=0;n<times.Length;n++)
                    {
                        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                        ulong now=Time.GetTicksUsec();
                        times[n]=now-last;
                        last=now;
                    }
                    Array.Sort(times);
                    float scale=SceneScale(output);
                    if(window.Size!=output || quality!=(economy?0:2) || economyScenery!=economy ||
                        renderLimit!=(economy?720:0) || useShadows==economy || useFocus==economy ||
                        useFlares==economy || !Mathf.IsEqualApprox(window.Scaling3DScale,scale) ||
                        window.Msaa3D!=SceneSamples(output,scale) || carClass!=kind || Variant!=variant)
                        throw new InvalidOperationException($"Grid profile changed at {track.Name} in {CurrentModel}");
                    bool first=seen.Add((kind,variant));
                    GD.Print(FormattableString.Invariant(
                        $"GRID_DRAW track={i} class={kind} variant={variant} first={first} shot={tvShot} m={race.Progress:F2} garageMs={garageUs*.001:F3} launchMs={launchUs*.001:F3} launchToDrawMs={firstDrawUs*.001:F3} transitionMs={transitionUs*.001:F3} warmP95Ms={times[18]*.001:F3} warmMaxMs={times[19]*.001:F3}"));
                }
                await capture($"Grid-{round}-{kind}");
                GD.Print($"Grid {++runs} · {track.Name} · {kind} · {CurrentModel} · {QualityNames[quality]} · {tvShot} · {TimeLabel(race.BestLap)} · confidence {race.Learned:P0}");
                if(!camera.IsPositionInFrustum(model.Position))
                    throw new InvalidOperationException($"Camera missed {CurrentModel} at {track.Name} · {tvShot}");
                if(round==1 || round==5)
                {
                    PauseRace(true); AskCrash(); ConfirmCrash();
                    for(int step=0;step<350 && !inRecovery;step++) TickSession(.1);
                    if(!inRecovery) throw new InvalidOperationException("No crash replay on "+track.Name);
                    while(reel<(LiftCut+DriveCut)*.5f) TickSession(.05);
                    if(rig==null || rig.Fleet!=recoveryFleet || !camera.GlobalTransform.IsFinite())
                        throw new InvalidOperationException("Bad recovery at "+track.Name);
                    await capture($"Lift-{i}-{kind}");
                    GD.Print($"Lift {kind} · {track.Name} · shot {recoveryShot} · fleet {recoveryFleet}");
                    while(reel<UnloadCut+.7f) TickSession(.05);
                    await capture($"Unload-{i}-{kind}");
                    if(i==1) RecoveryInput(Key.Space);
                    else for(int step=0;step<40 && !backInPit;step++) TickSession(.05);
                    var bay=PitBay.For(layout);
                    var stop=World(bay.Position,world.HeightAt(bay.Position));
                    if(!backInPit || model.Position.DistanceTo(stop)>.01f || System.Numerics.Vector2.Distance(race.Position,bay.Position)>.01f ||
                        model.Position.DistanceTo(OnDeck().Origin)<3)
                        throw new InvalidOperationException($"Bad delivery of {kind} at {track.Name}");
                }
                GD.Print($"GRID_STAGE teardown {track.Name} {kind}");
                EndSession();
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                GD.Print($"GRID_STAGE retired {track.Name} {kind}");
            }
        }
        if(runs!=expectedRuns)
            throw new InvalidOperationException($"Incomplete grid · {runs} stints");
        if(lowPower.HasValue)
        {
            int expected=0;
            for(int i=0;i<Garage.Cars;i++) expected+=Garage.ModelCount(i);
            if(seen.Count!=expected) throw new InvalidOperationException($"Grid missed models: {seen.Count}/{expected}");
            GD.Print($"GRID_MODELS models={seen.Count} lowPower={lowPower} stints={runs}");
        }
        GD.Print($"Grid probe passed · {runs} stints");
    }
}
