using System;

namespace TrackLab;

public sealed partial class HotLap
{
    // Truck only. One thermal mass represents all four discs. Spray water
    // is a consumable carried by the truck, independent of track wetness.
    const float DiscAmbient=25, SprayCapacity=200;
    public float BrakeTemperature { get; private set; }
    public float SprayWater { get; private set; }
    public bool Spraying { get; private set; }
    public bool SprayLow => _class==CarClass.Truck && SprayWater<=20;
    public bool BrakeHot { get; private set; }
    public float BrakeEfficiency => 1-.34f*Math.Clamp((BrakeTemperature-560)/240,0,1);

    void RefillBrakes(bool serviced)
    {
        SprayWater=SprayCapacity;
        Spraying=false;
        if(serviced) return; // A refill doesn't instantly cool the metal.
        BrakeTemperature=DiscAmbient;
        BrakeHot=false;
    }

    void UpdateTruckBrakes(float dt,float brakeForce)
    {
        // Gameplay calibration in SI units. Airflow increases the fraction
        // of excess temperature lost per second. Fans help in the pit box.
        float speed=Speed;
        float cooling=_state==State.Service?.021f:.0017f+.00009f*speed;
        BrakeTemperature-=(BrakeTemperature-DiscAmbient)*Math.Min(1,dt*cooling);
        Spraying=false;
        if(brakeForce>0 && speed>0)
        {
            // Friction at a locked tyre heats the road and rubber instead.
            // Approximate the fraction of travel at the discs from wheel slip.
            float rolling=0;
            foreach(var patch in _patches)
                if(patch.Load>0) rolling+=.25f*Math.Min(1,1+patch.LongitudinalSlip);
            BrakeTemperature+=brakeForce*speed*rolling*dt/36_000;
            if(AppliedBrake>.08f && speed>2 && BrakeTemperature>165 && SprayWater>0)
            {
                // About 0.55 L/s during typical Zolder braking events.
                float litres=Math.Min(SprayWater,dt*(.40f+.51f*AppliedBrake));
                if (!FixedConsumables) SprayWater-=litres;
                BrakeTemperature-=litres*9.5f;
                Spraying=SprayWater>0;
            }
        }
        BrakeHot=BrakeTemperature>=(BrakeHot?420:490);
    }
}
