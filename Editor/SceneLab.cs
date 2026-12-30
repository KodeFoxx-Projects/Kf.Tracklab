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
        public bool Live;
        public float? Station;
        public float Metres,InitialWater;
        public float Clock,Rain,Rush;
        public bool Weather,Lens,Spray,Cabin;
        public Transform3D Camera;
        public Camera3D.ProjectionType Projection;
        public float Fov,Near,Far,Size;
    }
    SceneLab? sceneLab;
    bool CanOpenLab=>view==View.Race && !race.FreeDrive && dialog==Dialog.None && practice==null && firstDrive==null &&
        !recordRace && !tvTest && !inRecovery && !race.NeedsRecovery && !race.StagingCrash &&
        !backInPit && !deskOpen && !mixOpen && !ConfirmingRecovery && !pitPanel && !lapScreen &&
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
        if(lab.Live)
        {
            if(lab.Time!=race.TimeOfDay || lab.Sky!=sky) ApplySceneConditions(lab.Time,lab.Sky);
            world.PreviewLights(lab.Shadows,lab.Indirect,lab.Lamps);
            QueueRedraw();
            return;
        }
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
        if(lab.Time==race.TimeOfDay) ApplySessionClock();
        else world.SetTimeOfDay(lab.Time);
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
        if(lab.Live)
        {
            // Never rewind the car, camera or weather clock after live driving.
            world.PreviewLights(useShadows,null,true);
            keyboardFocus=false;
            padArea=default;
            QueueRedraw();
            return;
        }
        OriginalCamera(lab);
        ApplySessionClock();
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
            lab.Live=true;
            sceneLab=lab;
            lastLabMark="";
            padArea=default;
            keyboardFocus=!usingPad;
            world.PreviewLights(lab.Shadows,lab.Indirect,lab.Lamps);
        }
        if(lab.Resume || apply) PauseRace(false);
        QueueRedraw();
    }

    void DrawSceneLab(SceneLab lab)
    {
        const float width=308;
        float height=lab.Live?586:554;
        float x=Size.X-width-16,y=(Size.Y-height)/2;
        Box(new(x,y,width,height),Panel,14);
        x+=16;
        Label("Scene lab",x,y+27,23,Text,bold);
        Label(lab.Live?"LIVE   /   UNTIMED":"Ctrl + F3",x+276,y+27,13,lab.Live?new Color("62e3ac"):Dim,bold,1);
        Label(lab.Live?(usingPad?"D-pad ↑ ↓   /   A change   /   B close":"PgUp / PgDn   ·   Enter changes value"):
            "Debug preview   /   Car paused",x,y+55,14,Dim);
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
        if(lab.Live)
            Row(2,"Camera",race.ServiceRemaining>0?serviceView is {} pit?PitViews[(int)pit]:"Pit TV":
                CameraNames[(int)angle],CycleRaceCamera);
        else
            Row(2,"Camera",lab.View switch {0=>"Current shot",1=>"Chase",2=>"Onboard",_=>"High angle"},
                ()=>{lab.View=(lab.View+1)%4;PreviewLab(lab);});
        Row(3,"Shadows",Toggle(lab.Shadows),()=>{lab.Shadows=!lab.Shadows;PreviewLab(lab);});
        bool dark=lab.Time is TrackTime.Night or TrackTime.Sunset;
        Row(4,"Floodlights",dark?Toggle(lab.Lamps):"Dusk or night",dark?()=>{lab.Lamps=!lab.Lamps;PreviewLab(lab);}:null);
        Row(5,"Indirect light",LabIndirect?Toggle(lab.Indirect):"Forward+ only",
            LabIndirect?()=>{lab.Indirect=!lab.Indirect;PreviewLab(lab);}:null);
        Line(x,y+315,x+276,y+315,Divider);
        Label(lab.Station.HasValue?$"PIN   {lab.Metres:F0} m":"ROAD AT CAR",x,y+336,12,High,bold);
        Label($"{race.Compound}   /   {race.TrackTempC:F1} °C",x+276,y+336,13,Text,bold,1);
        for(int i=0;i<46;i++)
        {
            var cell=race.SceneSurface(track.Width*((i+.5f)/46-.5f),lab.Station);
            Box(new(x+i*6,y+352,6,16),new Color("63594b").Lerp(new Color("3caff2"),cell.Water));
            if(cell.Cleared>.005f) Box(new(x+i*6,y+365,6,3),new Color("ffc56b"));
        }
        for(int i=0;i<3;i++)
        {
            var cell=race.SceneSurface(track.Width*(i-1)*.34f,lab.Station);
            float mid=x+46+92*i;
            Label(i==0?"Left":i==1?"Centre":"Right",mid,y+383,12,Dim,medium,.5f);
            Label($"{cell.Water:P0} wet",mid,y+402,13,Text,bold,.5f);
            Label($"{cell.Grip:F2}× grip",mid,y+420,12,Text,medium,.5f);
        }
        Label("Blue · water     Gold · tyre-cleared line",x,y+445,13,Dim);
        if(lab.Live)
        {
            Label($"Rain {race.Rainfall*100:F0}%    Tyres {race.LocalWetness*100:F0}% wet    {race.TyreGripFactor:F2}×",x,y+469,13,Text);
            Label(lastLabMark.Length>0?lastLabMark:"F8 logs a sample   ·   F9 opens the log",x,y+494,13,Dim);
            Button(new(x,y+522,87,38),lab.Station.HasValue?"Unpin":"Pin road",()=>
            {
                lab.Station=lab.Station.HasValue?null:race.SceneStation;
                lab.Metres=race.Progress;
                lab.InitialWater=race.SceneSurface(0,lab.Station).Water;
                QueueRedraw();
            },hint:"Pin road");
            Button(new(x+93,y+522,107,38),"Mark · F8",MarkLabSample,hint:"Mark sample");
            Button(new(x+206,y+522,70,38),"Close",()=>CloseLab(false),hint:"Close scene lab");
            if(lab.Station.HasValue)
            {
                float current=race.SceneSurface(0,lab.Station).Water;
                Box(new(16,Size.Y-138,248,40),Panel,10);
                Label($"Pin centre   {lab.InitialWater*100:F0}%  →  {current*100:F0}% wet",30,Size.Y-118,14,Text,medium);
            }
            DrawLabTyres(Size.Y-(lab.Station.HasValue?310:264));
            Box(new(16,Size.Y-92,248,76),Panel,12);
            Label($"{race.Speed*3.6f:F0} km/h    ·    {(race.Gear<0?"R":race.Gear.ToString())}",30,Size.Y-66,20,Text,bold);
            Label(race.AutoDrive?$"AI  {multiplier}×":"Manual",249,Size.Y-66,15,High,bold,1);
            string lap=race.Lap>0?$"Lap {race.Lap}":"Out lap";
            Label($"{lap}   /   {race.Progress:F0} m   ·   {race.Surface}",30,Size.Y-38,14,Dim);
            if(ConfirmingTakeover) Banner("Press again to take over",Text);
            return;
        }
        Label("Drive live keeps the panel open.",x,y+466,13,Text);
        Label("No records or lessons in this stint.",x,y+484,13,Dim);
        Button(new(x,y+502,61,36),"Back",()=>CloseLab(false),hint:"Close scene lab");
        Button(new(x+67,y+502,67,36),"Reset",()=>ResetLab(lab),hint:"Reset scene");
        Button(new(x+140,y+502,136,36),"Drive live",()=>CloseLab(true),primary:true,hint:"Drive live");
    }
}
