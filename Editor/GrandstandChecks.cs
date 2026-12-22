using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;
public partial class Studio
{
    // --smoke --stand-probe [--stand-profile]. Same pan and frame at
    // every turnout, independent of lap times and the TV cut sequence.
    async Task VerifyTerraces(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Isolated profile required.");
        GetWindow().SetFlag(Window.Flags.NoFocus,true);
        SetProcess(false);
        showFps=false;
        fpsText.Hide();
        bool render=DisplayServer.GetName()!="headless";
        bool timing=render && OS.GetCmdlineUserArgs().Contains("--stand-profile");
        var custom=examples.Single(c=>c.Name=="Meadow Club").Copy();
        custom.Name="Terrace study";
        custom.Props=[new TrackProp(PropKind.Grandstand,0,50,0) { Width=63,Length=26 }];
        var venues=new (Circuit c,CircuitWorld.StandType type)[] {
            (examples.Single(c=>c.Name=="Spa-Francorchamps"),CircuitWorld.StandType.Raidillon),
            (city[0],CircuitWorld.StandType.Quayside),
            (examples.Single(c=>c.Name=="Highbank Oval"),CircuitWorld.StandType.Main),
            (custom,CircuitWorld.StandType.Placed)
        };
        foreach(var (course,type) in venues)
        {
            void Check(bool good,string what)
            {
                if(!good) throw new InvalidOperationException($"Terrace {type} · {what}");
            }
            Switch(course.Copy());
            carClass=CarClass.Formula;
            autopilot=muted=true;
            PrepareRace();
            conditions=0;
            StartSession();
            hudHidden=true;
            controlsTime=0;
            sound.Silence(true);
            SetBroadcast(0);
            SetCinematicFocus(0,0,0);
            route.Hide();
            showingLineup=true;
            var stage=world.SeatingPlan.FirstOrDefault(b=>b.Type==type) ??
                throw new InvalidOperationException($"Missing terrace {type}");
            var axis=stage.Frame.Basis.X.Normalized();
            var front=stage.Frame.Basis.Z.Normalized();
            var target=stage.Frame.Origin+Vector3.Up*(stage.Spa?9.5f:5.2f);
            var expected=new int[4];
            foreach(bool economy in new[]{false,true})
            {
                world.SetEconomyScenery(economy);
                int prior=0;
                float lastVolume=0;
                for(int level=0;level<4;level++)
                {
                    world.SetCrowdLevel(level);
                    void Pose(float distance,bool zoom=false,float sweep=0)
                    {
                        // A tree borders the custom site's lawn. Keep both
                        // lenses inside that tree line for comparable pans.
                        bool lawn=type==CircuitWorld.StandType.Placed && distance==63;
                        camera.SetPerspective(zoom?12:lawn?59:40,.2f,4000);
                        var origin=target+front*(lawn?42:distance)+axis*4+Vector3.Up*(zoom?2:lawn?5:10);
                        camera.LookAtFromPosition(origin,target+axis*sweep);
                    }
                    Pose(52);
                    await frame();
                    int total=world.SeatingPlan.Sum(s=>s.Audience);
                    Check(total==4*(world.CloseGroups+world.FarGroups),"one representation per group");
                    Check(stage.Near!=economy && stage.Capacity>=400 && stage.Audience>prior,"attendance or detail");
                    if(!economy) expected[level]=stage.Audience;
                    Check(expected[level]==stage.Audience,"economy changed attendance");
                    float occupancy=(float)stage.Audience/stage.Capacity;
                    Check(Math.Abs(occupancy-world.Attendance)<.14f,"preset density");
                    prior=stage.Audience;
                    sound.FollowStands(details,camera,true,1);
                    Check(sound.CrowdLevel>lastVolume,"audible turnout");
                    lastVolume=sound.CrowdLevel;
                    GD.Print($"Stand {type} economy={economy} level={level} count={prior}/{stage.Capacity} total={total} close={world.CloseGroups} far={world.FarGroups} volume={lastVolume:F4} triangles={world.StandTriangles} instances={world.StandInstances}");
                    foreach(bool zoom in new[]{false,true})
                    {
                        string id=$"Stand-{type}-{(economy?"Low":"Full")}-{level}-{(zoom?"Lens":"Wide")}";
                        Pose(zoom?42:63,zoom);
                        await capture(id);
                        if(!timing) continue;
                        const int count=36;
                        var samples=new ulong[count];
                        ulong previous=Time.GetTicksUsec();
                        for(int i=-5;i<count;i++)
                        {
                            Pose(zoom?42:63,zoom,8*(2f*i/count-1));
                            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                            ulong now=Time.GetTicksUsec();
                            if(i>=0) samples[i]=now-previous;
                            previous=now;
                        }
                        Array.Sort(samples);
                        ulong Info(RenderingServer.RenderingInfo key)=>RenderingServer.GetRenderingInfo(key);
                        GD.Print($"StandTiming {id} p95={samples[(int)Math.Ceiling(.95*count)-1]/1000f:F2} draws={Info(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} video={Info(RenderingServer.RenderingInfo.VideoMemUsed)} triangles={world.StandTriangles} instances={world.StandInstances}");
                    }
                    Pose(94);
                    await frame();
                    Check(stage.Near!=economy,"early detail handover");
                    Pose(129);
                    await frame();
                    Check(!stage.Near && stage.Audience==prior && world.SeatingPlan.Sum(s=>s.Audience)==total,"far handover");
                    Pose(94);
                    await frame();
                    Check(!stage.Near,"hysteresis on the return");
                    Pose(52);
                    await frame();
                    Check(stage.Near!=economy && stage.Audience==prior && world.SeatingPlan.Sum(s=>s.Audience)==total,"return handover");
                }
            }
            world.SetEconomyScenery(false);
            showingLineup=false;
            EndSession();
        }
        // Min/max dimensions are legal in the desktop scenery editor.
        custom.Props=[
            new TrackProp(PropKind.Grandstand,0,50,0) { Width=2,Length=2 },
            new TrackProp(PropKind.Grandstand,500,50,90) { Width=512,Length=512 }
        ];
        Switch(custom);
        await frame();
        var placed=world.SeatingPlan.Where(b=>b.Type==CircuitWorld.StandType.Placed).ToArray();
        if(placed.Length!=2 || placed[0].Audience!=0 || placed[1].Audience==0 || placed[1].Capacity>1440)
            throw new InvalidOperationException("Resized grandstand seating bounds");
        GD.Print("Grandstand attendance and handovers passed");
    }
}
