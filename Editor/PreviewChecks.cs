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
        foreach(var type in new[]{CarClass.ClioCup,CarClass.M2CS})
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
        GD.Print("Club cars passed");
    }
}
