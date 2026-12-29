using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    enum TyreHud { Off, Compact, Detail }
    TyreHud hotlapHud=TyreHud.Compact,practiceHud=TyreHud.Compact;
    TyreHud TyreDisplay=>race.FixedConsumables?hotlapHud:practiceHud;

    // Let the driver read a short slide without changing physics or recorded
    // motion. A fresh lock or spin replaces it immediately on that wheel.
    readonly (int Tick,TyreMotion Motion)[] recentSlip=new (int,TyreMotion)[4];

    TyreMotion DisplayMotion(int i,TyreState tyre,WheelDamage fault)
    {
        ref var last=ref recentSlip[i];
        if(fault!=WheelDamage.Intact || tyre.Grip<=0 || tyre.Motion==TyreMotion.Unknown)
            last=default;
        else if(tyre.Motion is TyreMotion.Locked or TyreMotion.Spinning)
        {
            if(last.Motion!=tyre.Motion) last=(runTick,tyre.Motion);
        }
        else if(last.Motion!=TyreMotion.Unknown && runTick-last.Tick<SimulationHz*3/20)
            return last.Motion; // At least 150 ms from onset, in simulation time.
        else last=default;
        return tyre.Motion;
    }

    static string TyreCorner(int wheel)=>wheel switch {0=>"FL",1=>"FR",2=>"RL",3=>"RR",_=>""};
    static string WheelLabel(WheelDamage fault)=>fault switch
    {
        WheelDamage.Detached=>"Missing", WheelDamage.Hanging=>"Loose",
        WheelDamage.Torn=>"Torn", WheelDamage.Cracked=>"Rim",
        WheelDamage.Punctured=>"Flat", _=>"No load"
    };

    bool CanInspectCar=>practice==null && !inRecovery && !race.StagingCrash && !race.NeedsRecovery &&
        sceneLab==null && !deskOpen;
    static float TyreBottom(float height)=>height-52;
    float TyreHeight(TyreHud mode)=> (mode switch { TyreHud.Detail=>264, TyreHud.Compact=>230, _=>64 })
        +(carClass==CarClass.Truck?22:0);
    float TyreTop(float height)=>TyreBottom(height)-TyreHeight(TyreDisplay);

    void CycleTyres()
    {
        var next=(TyreHud)(((int)TyreDisplay+1)%3);
        if(race.FixedConsumables) hotlapHud=next;
        else practiceHud=next;
        SavePreferences();
    }

    // Nose up. Only use recorded values in replay, never the current car's faults.
    void DrawTyreReadings(float right,float bottom,Playback? replay=null)
    {
        bool live=replay==null;
        var mode=live?TyreDisplay:practiceHud;
        var frame=replay==null?default:replay.Tape[replay.Index];
        if(!live && (mode==TyreHud.Off || frame.Tyres==null)) return;
        bool detail=mode==TyreHud.Detail;
        float h=live?TyreHeight(mode):detail?226:192;
        float x=right-208,y=bottom-h,cx=x+104;
        Glass(x,y,208,h,.69f,.86f);
        var compound=live?race.Compound:frame.Compound;
        var badge=new Vector2(x+17,y+16);
        Dot(badge,13,Shade);
        DrawArc(badge,10.5f,0,Mathf.Tau,32,RaceCar.SidewallInk(compound),2.5f,true);
        Label(CompoundCode(compound),badge.X,badge.Y,12,White,bold,.5f);
        Label(live?CurrentModel.ToUpperInvariant():"REPLAY",x+34,y+16,12,White,bold,limit:79);
        Label(!live?"FRONT ↑":race.FixedConsumables?"HOTLAP · FIXED":"PRACTICE DAY",
            right-7,y+16,10,Soft,bold,1);
        Line(x+7,y+31,right-7,y+31,GlassEdge);
        if(mode!=TyreHud.Off)
        {
            float row=detail?82:65,mid=y+40+row;
            var metal=new Color("a6b8c8");
            var glass=new Color("22374c");
            // Schematic with two axles, front splitter, cabin, engine and rear wing.
            void Part(float dx,float dy,float w,float height,Color ink,int radius=2)=>
                Box(new(cx+dx-w/2,mid+dy-height/2,w,height),ink,radius);
            float axle=row*.5f;
            Part(0,-axle-15,37,4,live && race.FrontAeroLost?SlowColor:metal);
            Part(0,axle+15,39,4,live && race.RearAeroLost?SlowColor:metal);
            Part(0,-axle,48,4,live && race.SteeringDamage>0?CoastColor:metal);
            Part(0,axle,48,4,metal);
            bool formula=carClass==CarClass.Formula;
            Part(0,0,formula?11:30,row+29,metal,7);
            Part(0,3,formula?26:34,row-6,metal,7);
            Part(0,-3,formula?14:26,33,glass,7);
            Part(0,0,formula?8:20,15,metal,4);
            if(!formula)
            {
                Part(-11,-axle-9,6,3,White,1);
                Part(11,-axle-9,6,3,White,1);
                Part(-11,axle+10,6,3,SlowColor,1);
                Part(11,axle+10,6,3,SlowColor,1);
            }
            Label("↑",cx,mid-axle-5,13,Shade,bold,.5f);
            if(live)
            {
                bool engine=race.EngineDamage>0 || race.CoolingDamaged;
                Part(0,axle-2,25,14,race.EngineCut?SlowColor:engine?CoastColor:glass);
                Label(race.EngineCut?"OFF":"ENG",cx,mid+axle-2,10,engine && !race.EngineCut?Shade:White,bold,.5f);
                string part=MechanicalWarning;
                if(part=="") part=race.FrontAeroLost?"FRONT AERO":race.RearAeroLost?"REAR AERO":"";
                float statusY=mid+row+11;
                if(CanInspectCar)
                {
                    var area=new Rect2(x,y+32,208,statusY-y-20);
                    if(Hot(area)) Box(area,new Color("ffffff12"),4);
                    Register(area,TogglePitPanel,"Engine health, coolant and driving advice");
                }
                string status=race.EngineCut?"ENGINE OFF":race.EngineDamage>0?$"ENG DMG {race.EngineDamage:P0}":
                    part.Length>0?part:"ENGINE OK";
                Label(status,x+8,statusY,11,race.EngineCut?SlowColor:part.Length>0?CoastColor:Soft,bold);
                Label($"COOLANT {race.CoolantTempC:F0}°C",right-8,statusY,11,
                    race.ThermalWarning?SlowColor:race.CoolingDamaged?CoastColor:White,bold,1);
            }
            float optimum=live?race.TyreOptimum:TyreSetup.Select(carClass,compound,frame.Wetness).Optimum;
            for(int i=0;i<4;i++)
            {
                bool left=(i&1)==0;
                float l=left?x+8:right-73,top=y+40+row*(i/2);
                var tyre=frame.Tyres is {} saved?saved[i]:race.TyreAt(i);
                var fault=replay==null?race.Wheel(i):replay.Tape.Wheels(replay.Index)[i].Stage;
                bool loaded=tyre.Grip>0;
                float delta=tyre.TempC-optimum;
                // Fixed colour bands also bound the number of cached drawing styles.
                var heat=delta switch
                {
                    < -25=>new Color("50aaff"), < -11=>new Color("71d5ff"),
                    > 26=>new Color("ff5454"), > 13=>CoastColor, _=>GoColor
                };
                string thermal=delta switch { < -11=>"Cold", >26=>"Hot", >13=>"Warm",
                    _=>tyre.Motion==TyreMotion.Unknown?"Temp OK":"Ready" };
                var motion=live?DisplayMotion(i,tyre,fault):tyre.Motion;
                string state=!loaded || fault!=WheelDamage.Intact?WheelLabel(fault):
                    motion==TyreMotion.Locked?"Lock":motion==TyreMotion.Spinning?"Spin":
                    tyre.LockDamage>.05f?"Flat spot":
                    tyre.Pickup>.18f?"Dirty":tyre.Health<.2f?"Worn":thermal;
                float wheel=left?-24:24,dy=i<2?-axle:axle;
                Part(wheel,dy,13,28,Shade,3);
                if(fault!=WheelDamage.Detached) Part(wheel,dy,9,24,loaded?heat:Soft,3);
                if(fault!=WheelDamage.Intact || tyre.LockDamage>.05f)
                    Label("!",cx+wheel,mid+dy,14,fault==WheelDamage.Detached?White:Shade,bold,.5f);
                Label(TyreCorner(i),l,top+8,12,Soft,bold);
                if(loaded)
                    Label(Number(100*tyre.Health,"0")+"%",l+65,top+8,15,tyre.Health<.25f?CoastColor:White,bold,1);
                if(fault!=WheelDamage.Detached)
                    Label(Number(tyre.TempC,"0")+"°C",l,top+27,15,heat,bold);
                Label(state,l,top+46,13,state==thermal?heat:CoastColor,bold);
                if(detail && loaded)
                    Label("Grip ~"+Number(tyre.Grip,"0.00")+"×",l,top+64,11,Soft,bold);
                if(i<2) Line(l,mid-2,l+65,mid-2,GlassEdge);
            }
        }
        if(!live) return;
        if(carClass==CarClass.Truck)
        {
            Label($"BRAKES  {race.BrakeTemperature:F0} °C",x+8,bottom-41,11,race.BrakeHot?CoastColor:White,bold);
            string spray=race.ServiceRemaining>0?"REFILL":race.Spraying?"JET ON":"SPRAY";
            Label($"{spray}  {MathF.Ceiling(race.SprayWater):F0} L",right-8,bottom-41,11,
                race.SprayLow?CoastColor:race.Spraying?GoColor:White,bold,1);
        }
        Line(x+7,bottom-29,right-7,bottom-29,GlassEdge);
        Label($"FUEL {race.Fuel:P0}",x+8,bottom-15,11,!race.FixedConsumables && race.Fuel<.12f?CoastColor:White,bold);
        Label($"TRACK {trackTempC:F0}°C",cx+6,bottom-15,11,White,bold,.5f);
        string sky=SkyLabel switch
        {
            "Heavy rain"=>"Heavy", "Rain returning"=>"Rain",
            "Sunshine"=>"Sunny", "Clearing"=>"Easing", var label=>label
        };
        Label(sky.ToUpperInvariant(),right-7,bottom-15,11,Soft,bold,1,55);
    }
}
