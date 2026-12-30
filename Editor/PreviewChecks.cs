using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    async Task VerifyClubCars(Func<Task> frame,Func<string,Task> capture)
    {
        if(!isolated) throw new InvalidOperationException("Requires an isolated profile");
        SetProcessInput(false);
        foreach(var type in new[]{CarClass.ClioCup,CarClass.M2CS,CarClass.FunCup})
        {
            bool clio=type==CarClass.ClioCup;
            Switch((clio?examples[7]:airfield[2]).Copy());
            PrepareRace();
            ShowCar(type);
            int id=ClassId;
            garage.SetNumber(id,clio?12:50);
            garage.SetSponsor(id,0,clio?3:4);
            garage.SetSponsor(id,1,clio?4:3);
            garage.SetSponsor(id,2,54);
            garage.SetSponsor(id,0,54,true);
            if(Garage.ModelCount(id)!=1 || Variant!=0 || !garage.UseSponsorColours(id,true))
                throw new InvalidOperationException("One-make garage or palette");
            garage.SelectHelmetDesign(id,clio?0:4);
            Repaint(); await frame();
            await capture(type+"-Garage");
            OpenWorkshop();
            showroomYaw=clio?2.54f:.71f; showroomPitch=.23f; AimShowroom();
            await capture(type+"-Studio");
            CloseWorkshop();
            StartSession();
            for(int i=0;i<120*690 && race.BestLap<=0 && !race.NeedsRecovery;i++)
            {
                race.Step(StepTime,0,0,0);
                if(race.SplitCount!=recordedGates) RecordSplit();
            }
            SyncCapture();
            if(race.BestLap<=0 || race.NeedsRecovery || !camera.GlobalTransform.IsFinite())
                throw new InvalidOperationException("One-make lap "+type);
            await capture(type+"-Chase");
            CameraMode(Chase.Director);
            for(int i=0;i<110;i++) TickSession(1d/30);
            await capture(type+"-TV");
            GD.Print($"One-make lap · {track.Name} · {type} · {TimeLabel(race.BestLap)}");
            EndSession();
            await frame();
        }
        await VerifyTruckGarage(frame,capture);
        GD.Print("Club cars passed");
    }

    // --resolution 960x600 -- --smoke --club-probe. Use the same registered
    // controls as a player and reopen the saved data after every selection.
    async Task VerifyTruckGarage(Func<Task> frame,Func<string,Task> capture)
    {
        void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException($"Truck garage · {carClass} {Variant} · {detail}");
        }
        async Task Click(Vector2 point,Vector2? retiredButton=null)
        {
            Check(Hit(point)?.Click!=null,$"missing action at {point}");
            foreach(bool down in new[]{true,false})
            {
                using var e=new InputEventMouseButton { Position=point, ButtonIndex=MouseButton.Left, Pressed=down };
                _GuiInput(e);
            }
            if(retiredButton is { } stale)
                Check(Hit(stale)?.Click==null,"previous model still selectable before redraw");
            await frame();
        }
        async Task Choose(CarClass type)
        {
            int tab=Array.IndexOf(ClassOrder,type);
            Vector2? retired=carClass==CarClass.MonsterTruck?GaragePanel.Position+new Vector2(520,560):null;
            await Click(GaragePanel.Position+new Vector2(30+548*(tab+.5f)/ClassOrder.Length,117),retired);
            using var config=new ConfigFile();
            Check(carClass==type && config.Load(configPath)==Error.Ok &&
                config.GetValue("app","class",-1).AsInt32()==(int)type,"class persistence");
        }
        SetProcess(false);
        Switch(examples[0].Copy());
        PrepareRace();
        await frame();
        await Choose(CarClass.Truck);
        int semi=Variant;
        var names=new System.Collections.Generic.HashSet<string>();
        foreach(var type in new[]{CarClass.MonsterTruck,CarClass.StadiumTruck})
        {
            await Choose(type);
            for(int i=0;i<Garage.ModelCount((int)type);i++)
            {
                if(type==CarClass.MonsterTruck)
                {
                    var buttons=targets.Where(t=>t.Click!=null && t.Pad==PadFocus.Item &&
                        t.Area.GetCenter().X<GaragePanel.Position.X+578 &&
                        t.Area.GetCenter().Y-GaragePanel.Position.Y is >510 and <576).ToArray();
                    Check(buttons.Length==10,"model grid");
                    await Click(buttons[i].Area.GetCenter());
                }
                Check(Variant==i && names.Add(CurrentModel) && previewCar!=null,"distinct showroom model");
                await capture(CurrentModel.Replace(" ","")+"-Garage");
                string paint=Swatches[(i+2)%Swatches.Length];
                await Click(targets.Single(t=>t.Hint=="#"+paint.ToUpperInvariant()).Area.GetCenter());
                StartSession();
                Check(view==View.Race && model.DriverHead.IsEqualApprox(previewCar!.DriverHead),"driver placement");
                CancelCircuitFlyover();
                SyncCapture();
                foreach(var mode in new[]{Chase.Chase,Chase.Onboard,Chase.Director})
                {
                    CameraMode(mode);
                    Check(camera.GlobalTransform.IsFinite() && model.InCabin==(mode==Chase.Onboard) &&
                        (mode!=Chase.Onboard || camera.Near==model.CameraMount.Near),"camera "+mode);
                    if(i is 0 or 1 or 9) await capture(CurrentModel.Replace(" ","")+"-"+mode);
                }
                EndSession();
                await frame();
                // Reload both files through the same path as Studio startup.
                string directory=System.IO.Path.GetDirectoryName(configPath)!;
                carClass=CarClass.Formula;
                garage=new Garage(directory);
                Preferences(directory);
                Check(carClass==type && Variant==i && garage.Colour(ClassId,channel)==paint,"saved class, model and paint");
                PrepareRace();
                await frame();
            }
        }
        await Choose(CarClass.MonsterTruck);
        Check(Variant==9 && garage.Colour(ClassId,channel)==Swatches[11],"restore last monster");
        await Choose(CarClass.Truck);
        Check(Variant==semi && names.Count==11,"restore racing semi");
        Open(Dialog.None);
        SetProcess(true);
        GD.Print($"Truck garage passed · {GetWindow().Size} · {names.Count} models, paint, reopen and three cameras");
    }
}
