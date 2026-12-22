using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    // --smoke --circuit-probe --snetterton-views. Three cameras on the
    // same driving sample, then fixed views of the link roads and scenery.
    async Task VerifySnettertonViews(Func<string,Task> capture)
    {
        muted=autopilot=true;
        mechanicalTrouble=false;
        showFps=false;
        fpsText.Hide();
        foreach(var course in snetterton)
        {
            Switch(course.Copy());
            carClass=CarClass.Formula;
            PrepareRace();
            conditions=0;
            StartSession();
            sound.Silence(true);
            SetBroadcast(0);
            SetCinematicFocus(0,0,0);
            hudHidden=true;
            controlsTime=0;
            CameraMode(Chase.Chase);
            route.Hide();
            string id=course.Name[^3..];
            V pin=id switch {
                "100"=>Snetterton.Point(395,554),
                "200"=>Snetterton.Point(675,467),
                _=>Snetterton.Point(655,466)
            };
            var target=layout.Road.MinBy(s=>V.DistanceSquared(s.Position,pin)).Position;
            for(int i=0;i<120*380 && race.Lap<2 && !race.NeedsRecovery;i++)
            {
                if(V.Distance(target,race.Position)<11) break;
                race.Step(StepTime,0,0,0);
            }
            if(V.Distance(target,race.Position)>=11)
                throw new InvalidOperationException($"{course.Name} AI missed approach");
            SyncCapture();
            string prefix="Snet-"+id+"-";
            await capture(prefix+"Chase");
            FrameService(PitView.Onboard,default,0);
            await capture(prefix+"Onboard");
            CameraMode(Chase.Director);
            await capture(prefix+"TV");

            Task Look(string label,float x,float y,float height,Vector3 offset)
            {
                var point=Snetterton.Point(x,y);
                var centre=World(point,world.HeightAt(point)+height);
                camera.SetPerspective(39,.2f,4000);
                camera.LookAtFromPosition(centre+offset,centre);
                return capture(prefix+label);
            }
            showingLineup=true;
            await Look("Links",172,463,1,new(-23,120,72));
            await Look("Joins",172,463,1,new(28,66,-16));
            if(id=="300")
            {
                await Look("Bridge",690,467,4,new(-83,30,31));
                await Look("Bank",565,498,3,new(46,27,-92));
                await Look("Paddock",475,575,0,new(32,196,192));
                await Look("Sear",868,446,4,new(-43,14,57));
            }
            if(id=="100")
            {
                await Look("Hall",438,584,3,new(37,13,35));
                await Look("Pit",418,584,1,new(28,92,117));
            }
            showingLineup=false;
            GD.Print($"{course.Name} · closed spans {world.ClosedRoadSpans} · marks {world.ClosureMarks} · protected bays {world.Clearance.ProtectedBays}");
            EndSession();
        }
        GD.Print("Snetterton camera approaches passed");
    }
}
