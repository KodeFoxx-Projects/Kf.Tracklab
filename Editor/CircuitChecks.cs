using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    // At Eifel the two sides of the hairpin differ in height by several
    // metres. Check both the contact plane and where the car actually sits.
    void VerifyBarrierGround()
    {
        var study=new Circuit { Name="Grade study", Closed=true, Width=16,
            Points=[new(-98,180,45),new(400,180,48,Elevation:24),
                new(400,-180,45,Elevation:34),new(-98,-180,45,Elevation:14)] };
        int samples=0;
        float worst=0;
        foreach(var c in examples.Concat(airfield).Concat(city).Concat(snetterton).Append(kyalami).Append(study))
        {
            var course=Geometry.Build(c);
            foreach(bool quick in new[]{false,true})
            {
                world.Rebuild(c,course,quick);
                if(c.VenueId==Snetterton.Id)
                {
                    string site=Snetterton.IsInfield(c) ? "Tyrrell's paddock" : "Bentley Bridge";
                    if(world.MainStands.Count!=2 || world.FlyoverSite?.Name!=site ||
                        world.ClosedRoadSpans<=0 || world.ClosureMarks<=0 || world.Restaurant==null ||
                        world.PaddockTriangles<300 || world.PitDisplay==null || world.RaceControl.HasValue==Snetterton.IsInfield(c))
                        throw new InvalidOperationException($"{c.Name} landmarks or closed roads missing, quick={quick}");
                }
                var map=world.Clearance;
                int start=samples;
                for(int i=0;i<course.Road.Length-1;i++)
                for(int side=-1;side<=1;side+=2)
                {
                    var face=map.Face(i,side);
                    if(face.Material==BarrierMaterial.Open) continue;
                    var a=course.Road[i];
                    var b=course.Road[i+1];
                    float grade=CircuitWorld.BankGrade(a);
                    float ha=a.Height+side*map.Edge(i,side).Offset*grade;
                    float hb=b.Height+side*map.Edge(i+1,side).Offset*CircuitWorld.BankGrade(b);
                    Check(face.A,ha);
                    Check((face.A+face.B)*.5f,(ha+hb)*.5f);
                    Check(face.B,hb);
                    Check(face.A-SurfaceMap.Right(a.Tangent)*(side*1.6f),ha-side*1.6f*grade);
                    void Check(V p,float expected)
                    {
                        float error=Math.Abs(world.HeightAt(p)-expected);
                        if(!(error<.002f)) throw new InvalidOperationException(
                            $"{c.Name} barrier {i} side {side} quick={quick} ground error {error:F4} m");
                        worst=Math.Max(worst,error);
                        samples++;
                    }
                }
                if(start==samples) throw new InvalidOperationException($"{c.Name} no protected verge");
            }
        }
        foreach(var stock in snetterton)
        {
            var edited=stock.Copy();
            edited.Width+=1;
            var course=Geometry.Build(edited);
            world.Rebuild(edited,course,false);
            var mid=TrackEquipment.At(course.Pit,course.Pit[^1].Distance*.5f);
            if(world.Restaurant is not V hall || world.PitDisplay==null ||
               !world.Clearance.Fits(hall,V.Normalize(new V(1,-.38f)),32,28) ||
               world.RaceControl.HasValue==Snetterton.IsInfield(stock) ||
               world.RaceControl is V tower && !world.Clearance.Fits(tower,mid.Tangent,12,19))
                throw new InvalidOperationException($"{stock.Name} edited road overlaps paddock");
            var tree=new TrackProp(PropKind.Tree,hall.X,hall.Y,0);
            edited.Props=[tree];
            world.Rebuild(edited,Geometry.Build(edited),true);
            if(!world.VisibleProp(tree) || world.Restaurant!=null)
                throw new InvalidOperationException($"{stock.Name} paddock masks user object");
        }
        GD.Print($"Barrier ground passed · {samples} samples · max {worst*1000:F3} mm");
    }

    async Task VerifyCircuitFeatures(Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Isolated profile required.");
        if(OS.GetCmdlineUserArgs().Contains("--snetterton-views"))
        {
            GetWindow().SetFlag(Window.Flags.NoFocus,true);
            SetProcess(false);
            try { await VerifySnettertonViews(capture); }
            finally { SetProcess(true); }
            BeginShutdown();
            return;
        }
        void Check(bool success,string label)
        {
            if(!success) throw new InvalidOperationException(track.Name+" · "+label);
        }
        void Look(Vector3 target,Vector3 direction,float distance,float height,float lens)
        {
            camera.SetPerspective(lens,.1f,3600);
            camera.LookAtFromPosition(target+direction*distance+Vector3.Up*height,target);
        }
        SetProcess(false);
        muted=autopilot=true;
        SetBroadcast(0);
        foreach(var circuit in examples)
        {
            Switch(circuit.Copy());
            Check(details.PostCount>0,"marshal posts");
            Check(details.Boards.Length>0,"no marker boards");
            details.UpdateEquipment(0,0,false,"yellow");
            Check(details.WavingCount==details.PostCount,"single yellow");
            details.UpdateEquipment(0,0,false,"double yellow");
            Check(details.WavingCount==2*details.PostCount,"double yellow");
            details.ResetEquipment();
            Check(details.WavingCount==0,"flags stowed");
            var bay=PitBay.For(layout);
            Check(bay.Offset>5 && layout.Pit.Length>1,"bay too close to the fast lane");
            GD.Print($"{track.Name} · {details.PostCount} marshal posts · {details.Boards.Length} boards · bay offset {bay.Offset:F2} m");
        }
        VerifyBarrierGround();
        Switch(examples.Single(t=>t.Name=="Circuit Zolder").Copy());
        carClass=CarClass.Formula;
        StartSession();
        controlsTime=0; hudHidden=true;
        SetBroadcast(0);
        route.Visible=false;
        var box=race.Bay;
        Look(model.Position,World(V.Normalize(box.Forward*.52f-SurfaceMap.Right(box.Forward)*box.Side)),19,9,38);
        await capture("Pit-Bay");
        for(int i=0;i<120*380 && race.Lap==0;i++) race.Step(StepTime,0,0,0);
        SyncCapture(); ControlFrame(.1f);
        Check(race.Lap>0 && details.GreenGantry,"green after launch");
        var gate=TrackEquipment.Gantry(layout);
        Look(World(gate.Position,gate.Height+4.4f),World(-gate.Tangent),41,-1.7f,30);
        await capture("Gantry-Green");
        details.UpdateEquipment(.1f,0,true,"red");
        Check(!details.GreenGantry && details.GantryReds==5,"stop overrides green");
        await capture("Gantry-Red");
        var board=details.Boards[0];
        var dir=V.Normalize(board.Forward-SurfaceMap.Right(board.Forward)*board.Side*.78f);
        int before=race.Damage;
        Check(details.StrikeBoard(board.Position-dir*4,board.Position+dir*4,dir,1,2.1f,61)>0,"foam strike");
        race.BoardHit();
        ControlFrame(1.7f); ControlFrame(.01f);
        Check(details.DebrisOnRoad && race.Flag==TrackFlag.Yellow && race.Damage==before && details.WavingCount>0,"yellow for debris");
        var post=details.FirstPost;
        Look(post*new Vector3(1.76f,2,0),post.Basis.Z,13,.4f,30);
        details.UpdateEquipment(.36f,0,false,"yellow");
        var firstGrip=details.FirstWrist;
        await capture("Marshal-Yellow");
        details.UpdateEquipment(.36f,0,false,"double yellow");
        await capture("Marshal-Double");
        Check(firstGrip.DistanceTo(details.FirstWrist)>.055f,"wrist must swing with the pole");
        if(DisplayServer.GetName()!="headless") Check(details.GripAligned,"pole slipped from hand");
        firstGrip=details.FirstWrist;
        details.UpdateEquipment(0,0,false,"double yellow");
        Check(firstGrip==details.FirstWrist,"paused marshal");
        details.UpdateEquipment(.22f,0,false,"double yellow");
        await capture("Marshal-Swing");
        if(OS.GetCmdlineUserArgs().Contains("--marshal-reel") && DisplayServer.GetName()!="headless")
        {
            System.IO.Directory.CreateDirectory(ProbePath("Builds/Marshals"));
            captionMode=0;
            for(int i=0;i<60;i++)
            {
                details.UpdateEquipment(.05f,0,false,"double yellow");
                await capture($"Marshals/{i:000}");
            }
        }
        for(int i=0;i<120;i++) TickSession(.1);
        Check(!details.DebrisOnRoad && details.BoardDown(0) && details.FoamPieces==0 &&
            race.DebrisSeconds==0 && details.WavingCount==0 && details.GreenGantry,"cleanup and return to green");
        EndSession();
        Switch(examples.Single(t=>t.Name=="Highbank Oval").Copy());
        StartSession();
        SetBroadcast(0);
        controlsTime=0; hudHidden=true;
        bool banked=false;
        for(int i=0;i<120*300;i++)
        {
            race.Step(StepTime,0,0,0);
            if(i%6!=0 || race.Surface==Surface.Pit || race.Speed<30) continue;
            var at=SurfaceMap.Project(layout.Road,race.Position);
            if(Math.Abs(Geometry.BankingAt(layout,at.Distance))<13) continue;
            SyncCapture();
            V cross=SurfaceMap.Right(race.Forward)*3;
            float diff=world.HeightAt(race.Position+cross)-world.HeightAt(race.Position-cross);
            Check(Math.Abs(diff)>1.24f && Math.Abs(model.Rotation.Z)>.20f,"banked tyre contact");
            await capture("Highbank-Chase");
            route.Visible=false;
            // Shoot from the infield so the raised outer wall cannot hide the banked car.
            Look(model.Position,World(V.Normalize(race.Forward-SurfaceMap.Right(race.Forward)*.54f)),18,3,38);
            await capture("Highbank-Trackside");
            banked=true; break;
        }
        Check(banked,"car never reached a bank");
        EndSession();
        Switch(examples.Single(t=>t.Name=="Meadow Club").Copy());
        Open(Dialog.Library);
        await capture("Club-Library");
        GD.Print("Circuit equipment, bay, debris clearance and banking checks passed");
        SetProcess(true);
        BeginShutdown();
    }
}
