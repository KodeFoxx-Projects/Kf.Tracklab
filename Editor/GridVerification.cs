using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // Isolated --smoke --grid-probe. Every combination gets a real in-world
    // model, an out lap, a timed lap, a TV pass and a rendered camera check.
    async Task VerifyGrid(Func<string,Task> capture)
    {
        int runs=0;
        for(int i=0;i<examples.Length;i++)
        {
            GD.Print($"GRID_STAGE switch {examples[i].Name}");
            Switch(examples[i].Copy());
            foreach(var kind in Enum.GetValues<CarClass>())
            {
                GD.Print($"GRID_STAGE garage {track.Name} {kind}");
                int variant=(i+(int)kind)%Garage.ModelCount((int)kind);
                garage.SelectVariant((int)kind,variant);
                garage.SelectPattern((int)kind,(i+2*(int)kind)%6);
                femaleDriver=(runs&1)==0; femaleEngineer=(runs&2)==0;
                SetQuality((i/2+(int)kind)%3);
                // PrepareRace already shows the selected car. Avoid building
                // the previous class first and replacing it in the same frame.
                if(carClass!=kind) SelectEstimateCar(kind);
                var previous=previewCar;
                PrepareRace();
                GD.Print($"GRID_STAGE launch {track.Name} {kind}");
                StartSession();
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
                await capture($"Grid-{i}-{kind}");
                GD.Print($"Grid {++runs} · {track.Name} · {kind} · {CurrentModel} · {QualityNames[quality]} · {tvShot} · {TimeLabel(race.BestLap)} · confidence {race.Learned:P0}");
                if(!camera.IsPositionInFrustum(model.Position))
                    throw new InvalidOperationException($"Camera missed {CurrentModel} at {track.Name} · {tvShot}");
                if(i==1 || i==5)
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
        if(runs!=examples.Length*Garage.Cars)
            throw new InvalidOperationException($"Incomplete grid · {runs} stints");
        GD.Print($"Grid probe passed · {runs} stints");
    }
}
