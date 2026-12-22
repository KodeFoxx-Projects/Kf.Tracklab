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
        economyScenery=OS.GetCmdlineUserArgs().Contains("--snetterton-light");
        world.SetEconomyScenery(economyScenery);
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
            string prefix=(economyScenery?"Snet-Light-":"Snet-")+id+"-";
            if(!details.StripedBoards || details.BentleyPosts!=(id=="100"?0:2))
                throw new InvalidOperationException($"{course.Name} countdown boards or Bentley marshal coverage");
            await capture(prefix+"Chase");
            bool compare=OS.GetCmdlineUserArgs().Contains("--compare-halo") &&
                id!="100" && DisplayServer.GetName()!="headless";
            if(compare)
            {
                FrameService(PitView.Onboard,default,0);
                await CheckSign("Seated");
            }
            CameraMode(Chase.Onboard);
            route.Hide();
            await CheckSign("Onboard");
            async Task CheckSign(string name)
            {
                await capture(prefix+name);
                if(!compare) return;
                // Compare the signed fascia at five heights with the same lens
                // and car hidden. Keep sky and the approach road out of the count.
                using var actual=GetViewport().GetTexture().GetImage();
                model.Hide();
                await capture(prefix+name+"-Clear");
                model.Show();
                using var clear=GetViewport().GetTexture().GetImage();
                V span=Snetterton.Point(690,467);
                V along=V.Normalize(Snetterton.Point(691,467.035f)-span);
                var sign=span-along*5.24f;
                var right=SurfaceMap.Right(along);
                var rect=GetViewport().GetVisibleRect();
                int visible=0,total=0;
                foreach(float h in new[]{6.36f,6.7f,7.2f,7.75f,8.19f})
                for(int n=-80;n<=80;n++)
                {
                    var p=camera.UnprojectPosition(World(sign+right*(n*.1f),world.HeightAt(span)+h));
                    if(!rect.HasPoint(p)) throw new Exception("Sign out of frame");
                    int x=(int)(p.X*actual.GetWidth()/rect.Size.X),y=(int)(p.Y*actual.GetHeight()/rect.Size.Y);
                    var diff=clear.GetPixel(x,y)-actual.GetPixel(x,y);
                    if(Math.Abs(diff.R)+Math.Abs(diff.G)+Math.Abs(diff.B)<.09f) visible++;
                    total++;
                }
                GD.Print($"SIGN {id} {name} visible={visible}/{total}");
                if(name=="Onboard" && visible<total*.95f)
                    throw new InvalidOperationException("Roll hoop obscures the Bentley Bridge sign");
            }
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
            if(id!="100")
            {
                await Look("Countdown",500,467,1,new(-9,2,2));
                await Look("Post",672,477,1,new(-21,3,7));
                await Look("OnBridge",690,467,4,new(-34,42,-29));
                await Look("Landing",690,406,0,new(12,30,-21));
                await Look("Nelson",794,429,0,new(-43,14,-22));
                await Look("Murrays",692,616,0,new(42,14,-10));
                await Look("Coram",802,689,0,new(-52,19,-28));
            }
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
            if(world.RaceControl is V control)
            {
                var sample=layout.Pit.MinBy(s=>V.DistanceSquared(s.Position,control));
                V f=sample.Tangent,r=SurfaceMap.Right(f)*layout.PitSide;
                Task PitViewAt(string name,V point,float up,V offset,float eye)
                {
                    camera.SetPerspective(42,.2f,4000);
                    camera.LookAtFromPosition(World(point+offset,sample.Height+eye),World(point,sample.Height+up));
                    return capture(prefix+name);
                }
                await PitViewAt("Control",control,6,-r*36-f*14,9);
                await PitViewAt("Gallery",control-f*60,4,-r*22-f*34,5);
            }
            if(world.Restaurant==null || world.RaceControl.HasValue==(id=="100"))
                throw new InvalidOperationException($"{course.Name} missing paddock buildings or duplicate race control");
            GD.Print($"{course.Name} · imported paddock triangles {world.PaddockTriangles}");
            showingLineup=false;
            if(world.ClosureMarks<2)
                throw new InvalidOperationException($"{course.Name} missing a closed-road marking");
            GD.Print($"{course.Name} · closed spans {world.ClosedRoadSpans} · marks {world.ClosureMarks} · protected bays {world.Clearance.ProtectedBays} · Bentley posts {details.BentleyPosts} · striped {details.StripedBoards} · lighter {economyScenery}");
            EndSession();
        }
        GD.Print("Snetterton camera approaches passed");
    }
}
