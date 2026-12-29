using System;

namespace TrackLab;

public partial class Studio
{
    enum TyreHud { Off, Compact, Detail }
    TyreHud hotlapHud=TyreHud.Compact,practiceHud=TyreHud.Compact;
    TyreHud TyreDisplay=>race.FixedConsumables?hotlapHud:practiceHud;

    static string TyreCorner(int wheel)=>wheel switch {0=>"FL",1=>"FR",2=>"RL",3=>"RR",_=>""};
    static string WheelLabel(WheelDamage fault)=>fault switch
    {
        WheelDamage.Detached=>"Missing", WheelDamage.Hanging=>"Loose",
        WheelDamage.Torn=>"Torn", WheelDamage.Cracked=>"Rim",
        WheelDamage.Punctured=>"Flat", _=>"No load"
    };

    static float TyreHeight(TyreHud mode)=>mode==TyreHud.Detail?152:94;
    // Leave the Box and Show line controls below both tyre rows.
    float TyreBottom(float height)=>height-(carClass==CarClass.Truck?180:170);
    float TyreTop(float height)=>TyreBottom(height)-TyreHeight(TyreDisplay);

    void CycleTyres()
    {
        var next=(TyreHud)(((int)TyreDisplay+1)%3);
        if(race.FixedConsumables) hotlapHud=next;
        else practiceHud=next;
        SavePreferences();
    }

    // FL/FR then RL/RR, looking in the direction of travel. The load
    // gate is part of TyreAt. A wheel without contact has no grip reading.
    void DrawTyreReadings(float right,float bottom,Playback? replay=null)
    {
        var mode=replay==null?TyreDisplay:practiceHud;
        if(mode==TyreHud.Off) return;
        var frame=replay==null?default:replay.Tape[replay.Index];
        if(replay!=null && frame.Tyres==null) return;
        bool detail=mode==TyreHud.Detail;
        float row=detail?59:30,h=TyreHeight(mode),x=right-208,y=bottom-h;
        Glass(x,y,208,h,.58f,.85f);
        Label(replay!=null?"REPLAY":race.FixedConsumables?"HOTLAP · FIXED":"PRACTICE DAY",
            x+9,y+11,10,White,bold);
        Label("FRONT ↑",right-9,y+11,10,Soft,bold,1);
        Line(x+104,y+20,x+104,bottom-6,GlassEdge);
        Line(x+7,y+31+row,right-7,y+31+row,GlassEdge);
        for(int i=0;i<4;i++)
        {
            float l=x+8+103*(i%2),top=y+24+row*(i/2);
            if(i<2)
            {
                Label("LIFE",l+55,top,10,Soft,bold,1);
                Label("USE",l+91,top,10,Soft,bold,1);
            }
            var tyre=frame.Tyres is {} saved?saved[i]:race.TyreAt(i);
            var fault=replay==null?race.Wheel(i):replay.Tape.Wheels(replay.Index)[i].Stage;
            string corner=TyreCorner(i);
            Label(corner,l,top+16,12,White,bold);
            if(tyre.Grip<=0 || fault!=WheelDamage.Intact && !(detail && fault==WheelDamage.Punctured))
            {
                Label(WheelLabel(fault),l+90,top+16,11,fault==WheelDamage.Intact?Soft:CoastColor,bold,1);
                continue;
            }
            Label(Number(100*tyre.Health,"0")+"%",l+55,top+16,11,tyre.Health<.25f?CoastColor:White,bold,1);
            Label(Number(100*tyre.Utilisation,"0")+"%",l+91,top+16,11,tyre.Utilisation>=.95f?CoastColor:White,bold,1);
            if(!detail) continue;
            var patch=replay==null?race.Patch(i):default;
            string state=fault==WheelDamage.Punctured?"Flat":
                patch.Locked?"Lock":patch.LongitudinalSlip>.18f?"Spin":
                tyre.LockDamage>.48f?"Refit":tyre.Pickup>.18f?"Dirty":tyre.Health<.2f?"Worn":
                replay!=null?"Recorded":tyre.TempC<race.TyreOptimum-11?"Cold":
                tyre.TempC>race.TyreOptimum+26?"Hot":"Ready";
            Label(state,l,top+31,11,state is "Ready" or "Recorded"?Soft:CoastColor,bold);
            Label(Number(tyre.TempC,"0")+"°C",l+90,top+31,11,White,bold,1);
            string surface=replay!=null?"Grip":patch.Surface==Surface.WhiteLine?"Paint":patch.Surface.ToString();
            Label(surface,l,top+45,10,Soft,bold);
            Label("~"+Number(tyre.Grip,"0.00")+"×",l+90,top+45,11,White,bold,1);
        }
    }
}
