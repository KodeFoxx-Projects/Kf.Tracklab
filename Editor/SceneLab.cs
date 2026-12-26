using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    sealed class SceneLab
    {
        public TrackTime Time;
        public int Sky,View;
        public bool Resume,Shadows,Lamps,Indirect;
        public float Clock,Rain,Rush;
        public bool Weather,Lens,Spray,Cabin;
        public Transform3D Camera;
        public Camera3D.ProjectionType Projection;
        public float Fov,Near,Far,Size;
    }
    SceneLab? sceneLab;
    bool CanOpenLab=>view==View.Race && dialog==Dialog.None && practice==null && firstDrive==null &&
        !recordRace && !tvTest && !inRecovery && !race.NeedsRecovery && !race.StagingCrash &&
        !backInPit && !deskOpen && !mixOpen && !confirmCrash && !pitPanel && !lapScreen &&
        weatherChoice<0 && !pauseHelp && !benchmarking;
    static bool LabIndirect=>RenderingServer.GetCurrentRenderingMethod()=="forward_plus";

    void OpenLab()
    {
        var lab=new SceneLab {
            Resume=!racePaused, Camera=camera.Transform,Projection=camera.Projection,
            Size=camera.Size,Fov=camera.Fov,Near=camera.Near,Far=camera.Far,Cabin=model.InCabin,
            Rush=rainLevel>0?rainPaint.GetShaderParameter(rainRushParam).AsSingle():0,
            Rain=rainLevel,Weather=weatherActive,Clock=rainTime,Lens=lensRain?.Visible==true,
            Spray=spray?.Visible==true };
        PauseRace(true);
        sceneLab=lab;
        targets.Clear();
        keyboardFocus=!usingPad;
        padArea=default;
        lensRain?.Hide();
        spray?.Hide();
        ResetLab(lab);
    }

    void ResetLab(SceneLab lab)
    {
        lab.Time=race.TimeOfDay;
        lab.Sky=holdSceneSky || schedule!=null?sky:
            lab.Rain>.75f?4:lab.Rain>.3f?3:lab.Rain>0?2:changingWeather && race.Sunlight<.5f?1:0;
        lab.View=0;
        lab.Shadows=useShadows;
        lab.Indirect=LabIndirect && quality>=2;
        lab.Lamps=true;
        PreviewLab(lab);
    }

    void OriginalCamera(SceneLab lab)
    {
        camera.Transform=lab.Camera;
        camera.Size=lab.Size;
        camera.Fov=lab.Fov;
        camera.Near=lab.Near;
        camera.Far=lab.Far;
        camera.Projection=lab.Projection;
        model.CabinView(lab.Cabin);
        CabinRain(lab.Cabin);
    }

    void PreviewLab(SceneLab lab)
    {
        if(lab.View==0) OriginalCamera(lab);
        else
        {
            model.CabinView(lab.View==2);
            if(lab.View==2) model.MountLens(camera);
            else
            {
                camera.SetPerspective(58,.18f,4000);
                var eye=lab.View==1?new Vector3(0,3.3f,9):new Vector3(7,11,6);
                camera.LookAtFromPosition(model.Transform*eye,model.Position+Vector3.Up);
            }
        }
        float rain=RainTargets[lab.Sky];
        world.SetTimeOfDay(lab.Time);
        world.PreviewSky(rain,lab.Sky==0?1:0);
        world.PreviewLights(lab.Shadows,lab.Indirect,lab.Lamps);
        SetRainIntensity(rain);
        CabinRain(model.InCabin);
        ShowRain(lab.Clock,0);
        QueueRedraw();
    }

    void CloseLab(bool apply)
    {
        if(sceneLab is not {} lab) return;
        sceneLab=null;
        targets.Clear();
        OriginalCamera(lab);
        world.SetTimeOfDay(race.TimeOfDay);
        world.WetSurface(lab.Rain);
        world.UpdateTrackWater(race,changingWeather);
        world.PreviewLights(useShadows,null,true);
        SetRainIntensity(lab.Rain);
        weatherActive=lab.Weather;
        ShowRain(rainTime,lab.Rush);
        if(lensRain!=null) lensRain.Visible=lab.Lens;
        if(spray!=null) spray.Visible=lab.Spray;
        if(apply)
        {
            ApplySceneConditions(lab.Time,lab.Sky);
            Notify(WeatherPracticeNotice);
        }
        if(lab.Resume || apply) PauseRace(false);
        QueueRedraw();
    }

    void DrawSceneLab(SceneLab lab)
    {
        const float width=308,height=554;
        float x=Size.X-width-16,y=(Size.Y-height)/2;
        Box(new(x,y,width,height),Panel,14);
        x+=16;
        Label("Scene lab",x,y+27,23,Text,bold);
        Label("Ctrl + F3",x+276,y+27,13,Dim,bold,1);
        Label("Car paused   /   Compare this shot",x,y+55,14,Dim);
        void Row(int index,string name,string value,Action? change)
        {
            float top=y+75+index*39;
            Label(name,x,top+16,14,Text,medium);
            Button(new(x+111,top,165,32),value,change,hint:name,padDefault:index==0);
        }
        string Toggle(bool value)=>value?"On":"Off";
        Row(0,"Time of day",lab.Time switch {
            TrackTime.Morning=>"07:00   Morning",TrackTime.Day=>"13:00   Day",
            TrackTime.Sunset=>"18:00   Sunset",_=>"22:00   Night" },
            ()=>{lab.Time=StartTimes[(Array.IndexOf(StartTimes,lab.Time)+1)%4];PreviewLab(lab);});
        Row(1,"Weather",SkyNames[lab.Sky],()=>{lab.Sky=(lab.Sky+1)%SkyNames.Length;PreviewLab(lab);});
        Row(2,"Camera",lab.View switch {0=>"Current shot",1=>"Chase",2=>"Onboard",_=>"High angle"},
            ()=>{lab.View=(lab.View+1)%4;PreviewLab(lab);});
        Row(3,"Shadows",Toggle(lab.Shadows),()=>{lab.Shadows=!lab.Shadows;PreviewLab(lab);});
        bool dark=lab.Time is TrackTime.Night or TrackTime.Sunset;
        Row(4,"Floodlights",dark?Toggle(lab.Lamps):"Dusk or night",dark?()=>{lab.Lamps=!lab.Lamps;PreviewLab(lab);}:null);
        Row(5,"Indirect light",LabIndirect?Toggle(lab.Indirect):"Forward+ only",
            LabIndirect?()=>{lab.Indirect=!lab.Indirect;PreviewLab(lab);}:null);
        Line(x,y+315,x+276,y+315,Divider);
        Label("ROAD AT CAR",x,y+336,12,High,bold);
        Label($"{race.Compound}   /   {race.TrackTempC:F1} °C",x+276,y+336,13,Text,bold,1);
        for(int i=0;i<46;i++)
        {
            var cell=race.SceneSurface(track.Width*((i+.5f)/46-.5f));
            Box(new(x+i*6,y+352,6,16),new Color("63594b").Lerp(new Color("3caff2"),cell.Water));
            if(cell.Cleared>.005f) Box(new(x+i*6,y+365,6,3),new Color("ffc56b"));
        }
        for(int i=0;i<3;i++)
        {
            var cell=race.SceneSurface(track.Width*(i-1)*.34f);
            float mid=x+46+92*i;
            Label(i==0?"Left":i==1?"Centre":"Right",mid,y+383,12,Dim,medium,.5f);
            Label($"{cell.Water:P0} wet",mid,y+402,13,Text,bold,.5f);
            Label($"{cell.Grip:F2}× grip",mid,y+420,12,Text,medium,.5f);
        }
        Label("Blue · water     Gold · tyre-cleared line",x,y+445,13,Dim);
        Label("Drive applies time and weather only.",x,y+466,13,Text);
        Label("No records or lessons in this stint.",x,y+484,13,Dim);
        Button(new(x,y+502,61,36),"Back",()=>CloseLab(false),hint:"Close scene lab");
        Button(new(x+67,y+502,67,36),"Reset",()=>ResetLab(lab),hint:"Reset scene");
        Button(new(x+140,y+502,136,36),"Drive untimed",()=>CloseLab(true),primary:true,hint:"Drive untimed");
    }
}
