using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using V=System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    // --smoke --edge-probe. One driver, station and road offset regardless
    // of weather. The edited course never reads or writes a player project.
    async Task VerifyEdgeReferences(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Isolated profile required");
        SetProcess(false);
        var window=GetWindow();
        window.SetFlag(Window.Flags.NoFocus,true);
        if(OS.GetCmdlineUserArgs().Contains("--edge-1080"))
        {
            window.SetFlag(Window.Flags.Borderless,true);
            window.Size=new Vector2I(1920,1080);
            await frame();
            if(window.Size!=new Vector2I(1920,1080))
                throw new InvalidOperationException($"Expected 1080p, got {window.Size}");
        }
        showFps=mechanicalTrouble=false;
        fpsText.Hide();
        carClass=CarClass.Formula;
        autopilot=muted=true;
        bool motion=OS.GetCmdlineUserArgs().Contains("--edge-motion") && DisplayServer.GetName()!="headless";
        var edited=city[0].Copy();
        edited.Name="Quay study";
        var knot=edited.Points[3];
        edited.Points[3]=knot with {X=knot.X+4,Elevation=knot.Elevation+2};
        foreach(var (id,course) in new[]{("Spa",examples.Single(c=>c.Name=="Spa-Francorchamps")),
            ("Quay",city[0]),("Edit",edited)})
        foreach(bool light in new[]{false,true})
        {
            void Check(bool ok,string reason)
            {
                if(!ok) throw new InvalidOperationException($"Edge {id} light={light} {reason}");
            }
            economyScenery=light;
            world.SetEconomyScenery(light);
            ulong begin=Time.GetTicksUsec();
            Switch(course.Copy());
            ulong built=Time.GetTicksUsec();
            await frame();
            ulong ready=Time.GetTicksUsec();
            int count=details.ServiceBays.Count;
            string bay=id=="Spa"?"Ardennes":"Quay";
            GD.Print($"Edge {id} low={light} stations={count} boards={details.Boards.Length} switchMs={(built-begin)/1000f:F2} firstFramesMs={(ready-built)/1000f:F2}");
            Check(count!=0 && details.FittedBoards && details.BayCount(bay)==count &&
                  details.BayCount(id=="Spa"?"Quay":"Ardennes")==0 &&
                  details.BayCount("Hardware")== (light?0:count),"missing or stale groups");
            int Tris(string key)=>details.GetNode<MultiMeshInstance3D>(key).Multimesh.Mesh.GetFaces().Length/3;
            int units=Tris(bay)+(light?0:Tris("Hardware"));
            GD.Print($"Edge station assets {id} low={light} initialLoadUs={details.EquipmentLoadUs} bayTriangles={count*units} bayDraws={(light?1:2)}");
            var map=new ClearanceMap();
            map.Build(layout,track.Width*.5f,track.Forest,track.VenueId==Antwerp.Id);
            foreach(var site in details.ServiceBays)
                Check(map.BeyondRunoff(site.Centre,3.9f),"encroachment");
            int spaced=0;
            foreach(var approach in details.Boards.GroupBy(b=>b.Corner))
            {
                var first=approach.First();
                foreach(var b in approach.Skip(1))
                {
                    float d=Math.Abs(first.Distance+first.Metres-b.Distance-b.Metres);
                    Check(Math.Min(d,Math.Abs(layout.Length-d))<.035f,"board spacing");
                    spaced++;
                }
            }
            Check(spaced>0,"no countdown");
            foreach(var local in world.BayInverses)
            {
                var place=local.Inverse();
                Check(!world.InSight(place*new Vector3(2,2,-3),place*new Vector3(2,2,3)),"transparent shelter");
            }
            var focus=details.ServiceBays[0];
            var board=details.Boards[focus.Board];
            var target=SurfaceMap.AtDistance(layout.Road,Mathf.PosMod(board.Distance-24,layout.Length));
            foreach(int rain in new[]{0,3})
            {
                PrepareRace();
                conditions=rain;
                StartSession();
                CancelCircuitFlyover();
                SetWeather(rain==3?1:0);
                hudHidden=true;
                controlsTime=0;
                SetBroadcast(0);
                SetCinematicFocus(0,0,0);
                sound.Silence(true);
                int ticks=0;
                while(V.Distance(target,race.Position)>6 && ticks++<120*380 && !race.NeedsRecovery)
                    race.Step(StepTime,0,0,0);
                Check(V.Distance(target,race.Position)<=6,"missed braking zone");
                SyncCapture();
                string label=$"Edge-{id}-{(light?"Low":"High")}-{(rain==0?"Sun":"Rain")}";
                foreach(var lens in new[]{Chase.Chase,Chase.Director})
                {
                    CameraMode(lens);
                    if(lens==Chase.Director)
                    {
                        // Request the normal trackside camera cue at this
                        // station instead of the default opening helicopter.
                        float d=layout.StartDistance+race.Progress;
                        float toBridge=Mathf.PosMod(TrackEquipment.Gantry(layout).Distance-d,layout.Length);
                        SelectTvShot(d,toBridge,toBridge<26 || toBridge>layout.Length-18,false,false,true);
                        DirectCar(0);
                    }
                    route.Hide();
                    UpdateWeather(1/60f);
                    if(lens==Chase.Chase)
                    {
                        var marker=World(board.Position,world.HeightAt(board.Position)+.9f);
                        Check(!camera.IsPositionBehind(marker) && GetViewport().GetVisibleRect().HasPoint(
                              camera.UnprojectPosition(marker)),"100 m board out of frame");
                    }
                    await frame();
                    ulong Count(RenderingServer.RenderingInfo key)=>RenderingServer.GetRenderingInfo(key);
                    GD.Print($"EdgeCost {label} {lens} draws={Count(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} primitives={Count(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)}");
                    await capture(label+"-"+lens);
                    if(id=="Quay" && rain==3 && lens==Chase.Director &&
                       OS.GetCmdlineUserArgs().Contains("--edge-pan") && DisplayServer.GetName()!="headless")
                    {
                        var origin=camera.GlobalTransform;
                        var centreCar=model.Position+Vector3.Up*.55f;
                        int audience=world.SeatingPlan.Sum(x=>x.Audience);
                        var times=new ulong[60];
                        ulong previous=Time.GetTicksUsec();
                        for(int i=-5;i<60;i++)
                        {
                            float yaw=5*MathF.Sin(i*MathF.PI/30f);
                            camera.LookAtFromPosition(origin.Origin+origin.Basis.X*yaw,centreCar);
                            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                            ulong now=Time.GetTicksUsec();
                            if(i>=0) times[i]=now-previous;
                            previous=now;
                            Check(world.SeatingPlan.Sum(x=>x.Audience)==audience,"pan attendance");
                        }
                        Array.Sort(times);
                        GD.Print($"Yaw {label} audience={audience} far={world.FarGroups} close={world.CloseGroups} triangles={world.StandTriangles} instances={world.StandInstances} draws={Count(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} video={Count(RenderingServer.RenderingInfo.VideoMemUsed)} p95={times[56]/1000f:F2}");
                        foreach(int h in new[]{-5,5})
                        {
                            camera.LookAtFromPosition(origin.Origin+origin.Basis.X*h,centreCar);
                            await capture($"{label}-Yaw{h}");
                        }
                        camera.GlobalTransform=origin;
                    }
                }
                if(rain==0)
                {
                    showingLineup=true;
                    var centre=World(focus.Centre,world.HeightAt(focus.Centre)+1.55f);
                    var eye=World(target,world.HeightAt(target)+3.6f);
                    camera.SetPerspective(29,.2f,4000);
                    camera.LookAtFromPosition(eye,centre);
                    await capture(label+"-Bay");
                    if(motion)
                    {
                        // Cross the selected station and highest crest at a
                        // repeatable 216 km/h, independent of GPU cadence.
                        model.Hide();
                        var top=layout.Road.MaxBy(s=>s.Height);
                        foreach(var (part,d) in new[]{("Pass",board.Distance),("Crest",top.Distance)})
                        {
                            Vector3 Eye(float offset)
                            {
                                var s=TrackEquipment.At(layout.Road,d+offset);
                                return World(s.Position,s.Height+1.6f);
                            }
                            camera.SetPerspective(65,.2f,4000);
                            for(int step=-30;step<=20;step++)
                            {
                                camera.LookAtFromPosition(Eye(step*2),Eye(step*2+18));
                                if(step is -21 or -9 or 0 or 10) await capture($"{label}-{part}{step}");
                                else await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                            }
                        }
                    }
                    model.Show();
                    showingLineup=false;
                }
                Check(details.StrikeBoard(board.Position-board.Forward*3,board.Position+board.Forward,
                    board.Forward,1,2,49)==board.Metres && details.BoardDown(focus.Board),"board did not shear");
                details.ResetEquipment();
                Check(!details.BoardDown(focus.Board),"stale impact");
                EndSession();
            }
        }
        world.SetEconomyScenery(false);
        Switch(examples.Single(c=>c.Name=="Meadow Club").Copy());
        if(details.FittedBoards || details.ServiceBays.Count!=0 || world.BayInverses.Count!=0 || details.BayCount("Hardware")!=0 ||
            details.BayCount("Quay")!=0 || details.BayCount("Ardennes")!=0)
            throw new InvalidOperationException("Stale bays on club layout");
        GD.Print("Edge checks passed · 6 layouts/detail combinations · 12 approaches · cleared venue props");
    }
}
