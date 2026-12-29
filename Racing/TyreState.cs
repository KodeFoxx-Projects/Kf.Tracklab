using System;

namespace TrackLab;

// FL, FR, RL, RR. Grip is a multiplier on the dry reference, not a percent.
// The remaining values except tread temperature are fractions in [0,1].
internal readonly record struct TyreState(float TempC,float Wear,float Grip,float Health,
    float Pickup,float Utilisation,float LockDamage);

public sealed partial class HotLap
{
    struct Tread
    {
        internal float TempC, Wear, Pickup, LockDamage;
    }

    Tread[] _treads=new Tread[4];
    public float FrontTyreTemp => .5f*(_treads[0].TempC+_treads[1].TempC);
    public float RearTyreTemp => .5f*(_treads[2].TempC+_treads[3].TempC);
    public float TyreTemp
    {
        get => .5f*(FrontTyreTemp+RearTyreTemp);
        private set { for(int i=0;i<4;i++) _treads[i].TempC=value; }
    }
    public float Wear => .25f*(_treads[0].Wear+_treads[1].Wear+_treads[2].Wear+_treads[3].Wear);
    internal bool NeedsTyres
    {
        get
        {
            foreach(var t in _treads)
                if((1-t.Wear)*(1-t.LockDamage)<.08f || t.LockDamage>.48f) return true;
            return Wear>.8f;
        }
    }

    internal bool CleaningTyres
    {
        get
        {
            foreach(var t in _treads) if(t.Pickup>.18f) return true;
            return false;
        }
    }

    // Signed front/rear shake for the suspension pose only. Approximate
    // tread circumference for each class, independent of the frame rate.
    private float TreadPitch
    {
        get
        {
            if(Speed<3) return 0;
            float radius=_class==CarClass.Truck?.51f:.33f;
            float shake=0;
            for(int i=0;i<4;i++)
            {
                if(_patches[i].Load<=0 || !_patches[i].Rubber) continue;
                float depth=_treads[i].LockDamage+(Wheel(i)==WheelDamage.Punctured?.12f:0);
                if(depth>0) shake+=(i<2?1:-1)*depth*(float)Math.Sin(_wheelTravel[i]/radius);
            }
            return Math.Clamp(shake,-1,1)*.025f*Math.Clamp((Speed-3)/12,0,1);
        }
    }

    private void FreshTreads(float temperature)
    {
        Array.Clear(_patches);
        Array.Clear(_treads);
        TyreTemp=temperature;
    }

    private float TreadGrip(int i)
    {
        ref var t=ref _treads[i];
        float grip=Vehicle.TyreFactor(t.TempC+(89-TyreOptimum),t.Wear);
        return grip*(1-.13f*t.Pickup-.08f*t.LockDamage);
    }
    internal float ConditionGrip => .25f*(TreadGrip(0)+TreadGrip(1)+TreadGrip(2)+TreadGrip(3));
    public float TyreGripFactor => _rubber.Grip * ConditionGrip;

    // Gentle unloading over a transverse seam. Cap the reduction at 3.5%
    // and restore the tread budget as soon as the contact clears the slab.
    private float WheelGrip(int i) => (1-.035f*_patches[i].Joint)*(Wheel(i) switch
    {
        WheelDamage.Intact => TreadGrip(i),
        WheelDamage.Punctured => .55f*TreadGrip(i),
        WheelDamage.Torn or WheelDamage.Cracked => .2f,
        _ => 0
    });

    internal TyreState TyreAt(int i)
    {
        ref var t=ref _treads[i];
        ref var p=ref _patches[i];
        float life=(1-t.Wear)*(1-t.LockDamage);
        float health=Wheel(i) switch { WheelDamage.Intact=>life, WheelDamage.Punctured=>.25f*life, _=>0 };
        bool loaded=p.Load>0 && Wheel(i) is WheelDamage.Intact or WheelDamage.Punctured;
        float grip=loaded ? WheelGrip(i)*p.SurfaceFactor*SlidingGrip(p) : 0;
        return new(t.TempC,t.Wear,grip,health,t.Pickup,loaded?p.Utilisation:0,t.LockDamage);
    }

    // Game tuning. Distribute load and slip work locally while preserving
    // the class/compound heat budget for a balanced pair of rolling tyres.
    private void WorkTyres(float dt,float demand,float longitudinal)
    {
        float distance=dt*Speed;
        float tread=Speed*(.058f*demand+Slip*(.04f+.085f*Slip));
        float heating=_rubber.Heating*(Speed*.014f+tread);
        float bias=-longitudinal*(longitudinal<0?.22f:_car.FrontDrive?-.30f:.30f);
        float sink=TimeOfDay==TrackTime.Day?26:26+.35f*(TrackTempC-StartingTemperature(TrackTime.Day,Wetness));
        float totalLoad=_patches[0].Load+_patches[1].Load+_patches[2].Load+_patches[3].Load;
        for(int i=0;i<4;i++)
        {
            ref var p=ref _patches[i];
            ref var t=ref _treads[i];
            if(!p.Rubber) continue;
            float relative=t.TempC+(89-TyreOptimum);
            float cooling=(t.TempC-sink)*(.009f+Speed*(.00035f+.00021f*p.Water))
                +Math.Max(0,relative-85)*(.015f+Speed*.0007f)
                +Math.Max(0,relative-125)*(.035f+Speed*.0003f);
            t.TempC-=dt*cooling;
            if(p.Load<=0) continue;
            float weight=Math.Min(2,4*p.Load/totalLoad);
            float lateral=2*p.Load/(p.Load+_patches[i^1].Load)-1;
            float work=heating+(i<2?1:-1)*tread*bias;
            t.TempC+=dt*work*(1+.24f*lateral);
            float scrub=.5f*(TreadScrub+p.Scrub);
            float abrasion=distance*_rubber.Wear*(.000003f+.000009f*demand*demand+.00002f*scrub);
            t.Wear=Math.Min(1,t.Wear+abrasion*(.55f+.45f*weight));
            if(p.Locked)
                t.LockDamage=Math.Min(1,t.LockDamage+distance*.00075f*weight*(1-.65f*p.Water));
            float pickup=p.Surface switch { Surface.Grass=>.035f, Surface.Gravel=>.055f, _=>-.007f-.01f*p.Water };
            t.Pickup=Math.Clamp(t.Pickup+distance*pickup,0,1);
        }
    }
}
