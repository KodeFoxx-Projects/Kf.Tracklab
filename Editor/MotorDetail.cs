using System;
using Godot;

namespace TrackLab;

internal enum GearAccent { Cut, Rumble, Blip, Jet, Bloom, Fork, Double, Blade, Fan }

public partial class TrackAudio
{
    int shiftSequence;

    // One selection per upshift, independent of the audio mixer and camera.
    internal static int AfterfireVariant(int previousGear,HotLap car)=>
        ((int)(car.SceneStation/17)+car.Lap*7+previousGear*5)%6;

    // Called by both the exhaust effect and the mixer, even if the player
    // mutes one. Only loaded petrol upshifts can leave fuel in the exhaust.
    internal static float Afterfire(CarClass model,int previousGear,HotLap car)
    {
        if(previousGear<1 || car.Gear!=previousGear+1 || car.EngineCut || car.NeedsRecovery || car.Surface==Surface.Pit ||
            car.Speed<18 || car.Rpm<.61f || car.Throttle<.74f || car.Brake>.1f) return 0;
        int chance=model switch
        {
            CarClass.GT=>44, CarClass.Formula=>19, CarClass.M2CS=>32, CarClass.ClioCup=>16,
            CarClass.MonsterTruck=>53,CarClass.StadiumTruck=>37,_=>0
        };
        // Use the lap and road sector instead of consuming simulation RNG.
        int eventId=(int)(car.SceneStation/23)+car.Lap*113+previousGear*47+(int)model*17;
        int roll=(eventId*61)%101;
        return chance>0 && roll<chance ? (.45f+.55f*roll/chance)*car.Throttle : 0;
    }

    void GearSound(int nextGear,float pulse,int variant)
    {
        int variation=(++shiftSequence*37+Math.Abs(nextGear)*13)%97;
        float ratio=(.945f+.0011f*variation+.012f*(Math.Abs(nextGear)-3))*BroadcastPitch;
        shift.VolumeLinear=(upshift?.135f:.105f)*(.58f+.42f*load);
        shift.PitchScale=(model==CarClass.Formula?1.16f:model==CarClass.Truck?.82f:1)*ratio;
        shift.Play();
        if(gear<1 || nextGear<1) return;

        bool fire=pulse>0 && model!=CarClass.Truck;
        var accent=!upshift ? GearAccent.Blip : fire ? (GearAccent)((int)GearAccent.Jet+variant) :
            pulse>0 ? GearAccent.Rumble :
            load>.55f && variation<(model==CarClass.Truck?68:40) ? GearAccent.Rumble : GearAccent.Cut;
        bark.Stream=bursts[(int)model][(int)accent];
        // Keep the delayed second report aligned to its second flash.
        bark.PitchScale=fire ? BroadcastPitch : ratio;
        bark.VolumeLinear=fire ? .40f+.16f*pulse : accent switch
        {
            GearAccent.Rumble=>.38f*load+.085f*pulse,
            GearAccent.Blip=>.24f+.16f*rev,
            _=>.17f+.12f*load
        };
        bark.Play();
    }
}
