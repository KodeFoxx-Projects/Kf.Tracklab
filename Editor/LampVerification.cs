using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class Studio
{
    // Exercise the same world-space sources as the lens pass, without drawing a frame.
    void VerifyLamps()
    {
        static void Check(bool ok,string label)
        {
            if (!ok) throw new InvalidOperationException("Lamp verification failed for "+label);
        }
        var lights=new List<(Vector3 Position,Vector3 Axis,Color Tint,float Power)>();
        void Collect(Vector3 position,Vector3 axis,Color tint,float power,float radius)
        {
            Check(position.IsFinite() && (axis==Vector3.Zero || axis.IsNormalized()) &&
                power is >0 and <=1.001f && float.IsFinite(radius) && radius>0,"source geometry and output");
            lights.Add((position,axis,tint,power));
        }
        void Signals(int red,bool green,string flag="")
        {
            details.UpdateEquipment(0,red,green,flag);
            lights.Clear();
            details.CollectLensLights(Collect);
        }
        try
        {
            for (int n=0;n<=5;n++)
            {
                Signals(n,false);
                Check(lights.Count==n && lights.TrueForAll(l=>l.Tint.R>l.Tint.G),"start sequence "+n);
            }
            Signals(5,true);
            Check(lights.Count==5 && lights.TrueForAll(l=>l.Tint.G>l.Tint.R),"green release");
            Signals(0,false,"double yellow");
            Check(lights.Count>=4 && lights.Count%2==0 && lights.TrueForAll(l=>l.Tint.G>l.Tint.B),"double yellow");
        }
        finally { Signals(0,false); }
        Check(lights.Count==0,"signals off");

        int lampSets=0;
        var car=new RaceCar { Position=new(12,1,7), Rotation=new(0,.63f,0) };
        AddChild(car);
        try
        {
            foreach (var type in Enum.GetValues<CarClass>())
            for (int variant=0;variant<Garage.ModelCount((int)type);variant++)
            {
                lampSets++;
                car.Setup(type,variant);
                Check(car.DiscGlow(0)==0,"cool brakes on fresh model");
                car.BrakeHeat(.65f,.2f,32);
                Check(car.DiscGlow(0)==0,"light braking leaves discs dark");
                car.BrakeHeat(4,.39f,194/3.6f);
                Check(car.DiscGlow(0)==0,"sustained moderate braking at speed stays dark");
                car.BrakeHeat(3,1,17);
                Check(car.DiscGlow(0)==0,"low-speed full braking stays dark");
                car.BrakeHeat(16,0,45);
                car.BrakeHeat(1,type switch {CarClass.Formula=>.48f,CarClass.GT=>.53f,_=>.51f},55);
                Check(car.DiscGlow(0) is >.55f and <.85f,"sustained hard braking produces red heat");
                car.BrakeHeat(16,0,45);
                car.BrakeHeat(.1f,1,55);
                Check(car.DiscGlow(0)<.1f,"no initial flash at full pressure");
                car.BrakeHeat(.2f,1,55);
                Check(car.DiscGlow(0) is >.25f and <.6f,"discs brighten progressively");
                car.BrakeHeat(.2f,1,55);
                Check(car.DiscGlow(0) is >.6f and <.9f,"half-second braking ramp");
                car.BrakeHeat(.5f,1,55);
                Check(car.DiscGlow(0)>.95f && car.DiscGlow(2)>.60f,"hot front and rear rotors");
                car.BrakeHeat(.5f,0,45);
                Check(car.DiscGlow(0) is >.35f and <.7f,"heat lingers after release");
                car.BrakeHeat(.5f,0,45);
                Check(car.DiscGlow(0) is >.05f and <.25f,"glow fades on exit");
                car.BrakeHeat(1,0,45);
                Check(car.DiscGlow(0)==0,"coasting extinguishes visible heat");
                car.BrakeHeat(1,1,55);
                car.DamageWheel(0,true,35);
                Check(car.DiscGlow(0)==0,"no floating rotor");
                car.Repair();
                Check(car.DiscGlow(1)==0,"cold rotors on repair");
                for (int step=0;step<3;step++)
                {
                    bool braking=step==1;
                    car.Animate(0,0,braking);
                    lights.Clear();
                    car.CollectLensLights(Collect);
                    int front=0,rear=0,roofLeft=0,roofRight=0;
                    foreach (var lamp in lights)
                    {
                        var local=car.ToLocal(lamp.Position);
                        float facing=lamp.Axis.Dot(car.GlobalBasis.Z);
                        if (local.Z<0 && facing<0 && lamp.Tint.B>lamp.Tint.R) front++;
                        if (local.Z>0 && facing>0 && lamp.Tint.R>lamp.Tint.B) rear++;
                        // Ridgeback's roll bar sits behind the cab. Its two
                        // white driving-light banks face forward above the roof.
                        if (local.Z>0 && local.Y>3.36f && facing<-.99f && lamp.Tint.B>lamp.Tint.R)
                        {
                            if(local.X<0) roofLeft++;
                            if(local.X>0) roofRight++;
                        }
                    }
                    int perSide=type==CarClass.MonsterTruck && variant==0?1:0;
                    Check(roofLeft==perSide && roofRight==perSide && front+rear+roofLeft+roofRight==lights.Count &&
                        front==(type==CarClass.Formula?0:2) &&
                        (braking?rear>0:rear==0),$"{type} variant {variant} brake step {step}");
                }
            }
            car.Setup(CarClass.GT,1);
            car.BreakParts(0,45);
            lights.Clear();
            car.CollectLensLights(Collect);
            Check(lights.Count==0,"no power on a detached front panel");
            car.Repair();
            car.CollectLensLights(Collect);
            Check(lights.Count==2,"repaired headlights");
            car.Setup(CarClass.Truck,1);
            lights.Clear();
            car.CollectLensLights(Collect);
            var original=lights[0];
            car.Crush(-1,46);
            lights.Clear();
            car.CollectLensLights(Collect);
            Check(!lights.Contains(original),"dented cab lamp");
            car.Repair();
            lights.Clear();
            car.CollectLensLights(Collect);
            Check(lights.Contains(original),"repaired cab lamp");
        }
        finally { car.Free(); }

        var truck=new RecoveryRig();
        AddChild(truck);
        try
        {
            for (int step=0;step<2;step++)
            {
                if (step==1) truck.Animate(.5f/1.95f,0,Vector3.Zero,1,2);
                lights.Clear();
                truck.CollectLensLights(Collect);
                Check(lights.Count==6 && lights.FindAll(l=>l.Axis.Z<0).Count==2 &&
                    lights.FindAll(l=>l.Axis.Z>0).Count==2,"recovery cab and deck");
                var flash=lights.Find(l=>l.Axis==Vector3.Zero && l.Power>.9f);
                Check(flash.Power>.9f && (flash.Position.X<0)==(step==0),"alternating amber beacons");
            }
        }
        finally { truck.Free(); }
        GD.Print($"Gantry, marshal panels, {lampSets} vehicle lamp sets and recovery beacons passed");
    }
}
