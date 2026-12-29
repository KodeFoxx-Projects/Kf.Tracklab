using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    DriveAssist driveAssist=DriveAssist.Assisted;
    bool assistOptions;

    void DrawDrivingAids(float x,float y,float right)
    {
        Label("Manual driving",x,y+106,22,Text,bold);
        Label("One setting covers keyboard, controller and switching between them.",x,y+140,15,Dim);
        foreach(var aid in Enum.GetValues<DriveAssist>())
        {
            string detail=aid switch
            {
                DriveAssist.Off=>"Direct pedals. You control lockups and wheelspin.",
                DriveAssist.Sport=>"Lighter brake and traction control. Faster pedal response on keys.",
                _=>"Smooth key presses and stronger brake and traction control. Recommended."
            };
            float top=y+168+(int)aid*94;
            var row=new Rect2(x,top,right-x,82);
            bool active=driveAssist==aid;
            Box(row,active?Active:Hot(row)?Hover:Ink,8);
            Label(aid.ToString(),x+20,top+24,16,active?High:Text,bold);
            if(active) Icon("check",new(right-27,top+40),High,22);
            Label(detail,x+20,top+54,14,Dim);
            Register(row,()=>
            {
                if(driveAssist==aid) return;
                driveAssist=aid;
                SaveController();
                QueueRedraw();
            },detail,active?PadFocus.Initial:PadFocus.Item);
        }
        Label(view==View.Race?$"Current session stays on {race.Assist}. Changes apply next session.":
            "The choice is fixed for each session. AI driving uses its own controls.",x,y+483,14,Text,medium);
    }
}
