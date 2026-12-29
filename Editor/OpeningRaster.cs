using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    // Thin diagonal timing gates sweep across selected cuts. The long
    // sunset-to-rain pass deliberately has no raster, wipe or flash.
    void OpeningSweep(float at,float seconds,int direction=1)
    {
        float u=(opening-at)/seconds+.5f;
        if(u<=0 || u>=1) return;
        float w=Size.X,h=Size.Y,s=Math.Min(w/1280,h/720);
        if(s<=0) return;
        float gain=MathF.Sin(MathF.PI*u);
        float centre=Mathf.Lerp(-h*.46f,w+h*.46f,direction>0?u:1-u);
        Stripe(centre,3*s,new Color(Colors.White,.82f*gain));
        Stripe(centre-direction*15*s,7*s,new Color(SignalRed,.88f*gain));
        Stripe(centre-direction*45*s,31*s,new Color(Colors.White,.11f*gain));
        for(int i=1;i<=5;i++)
            Stripe(centre-direction*(58+i*18)*s,s,new Color(Colors.White,(.43f-i*.07f)*gain));
        float step=44*s;
        for(float y=h*.075f;y<h*.94f;y+=step)
        {
            float x=centre+.49f*(h*.5f-y);
            for(int j=1;j<=6;j++)
            {
                float tick=x-direction*step*j;
                var colour=new Color(Colors.White,gain*(.66f-j*.09f));
                Line(tick-4*s,y,tick+4*s,y,colour,1.4f*s);
                Line(tick,y-4*s,tick,y+4*s,colour,1.4f*s);
            }
        }
    }
}
