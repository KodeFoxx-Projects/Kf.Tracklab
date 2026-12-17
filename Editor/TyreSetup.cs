using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] Conditions=["Dry","Drizzle","Damp","Heavy rain"];
    static readonly float[] SurfaceWater=[0,.2f,.45f,1];
    int conditions;
    float wetness=>practice!=null ? 0 : SurfaceWater[tvTest?tvConditions:conditions];
    TyreCompound? selectedTyres;
    bool explicitTyres=>selectedTyres.HasValue;
    TyreCompound DryCompound=>DryTyre(program);
    TyreCompound DryTyre(RunPlan plan)=>plan==RunPlan.Qualifying && carClass!=CarClass.Truck
        ? TyreCompound.Soft : TyreOptions.Default(carClass);
    TyreCompound SuggestedCompound=>SuggestedAt(wetness);
    TyreCompound SuggestedAt(float amount,RunPlan? plan=null)=>amount switch
    {
        >=.75f=>TyreCompound.Wet,
        >0 when carClass==CarClass.Formula=>TyreCompound.Intermediate,
        >=.4f=>TyreCompound.Wet,
        _=>DryTyre(plan??program)
    };
    TyreCompound SelectedCompound=>tvTest ? BenchmarkTyre : practice!=null ? TyreOptions.Default(carClass)
        : selectedTyres ?? (program==RunPlan.Qualifying ? DryCompound : SuggestedCompound);
    string TyreSetupLabel=>$"{SelectedCompound}  /  {Conditions[conditions]}";
    void SelectRunPlan(RunPlan plan)
    {
        program=plan;
        ChooseRubber(null);
    }
    void ChooseRubber(TyreCompound? compound)
    {
        selectedTyres=compound;
        previewCar?.SetCompound(SelectedCompound);
        showroom.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        QueueRedraw();
    }
    void OpenTyreSetup()=>Open(Dialog.Tyres);

    // Keep the live setup and its timing key untouched until the driver confirms.
    int weatherChoice=-1;
    bool CanChangeWeather=>racePaused && practice==null && !tvTest && !recordRace &&
        !inRecovery && !race.NeedsRecovery && !race.StagingCrash;
    void PreviewWeather(int choice)
    {
        forecastOpen=false;
        weatherChoice=choice;
        padArea=default;
        targets.Clear();
        QueueRedraw();
    }
    void StepWeather(int step)=>PreviewWeather((weatherChoice+step+Conditions.Length)%Conditions.Length);
    bool CanRestartWeather()=>CanChangeWeather && weatherChoice>=0 && (weatherChoice!=conditions || changingWeather) &&
        Vehicle.CanLaunch(layout,carClass,program,SuggestedAt(SurfaceWater[weatherChoice]),SurfaceWater[weatherChoice]);
    void RestartWeather()
    {
        if(!CanRestartWeather()) return;
        int next=weatherChoice;
        var cameraMode=angle;
        autopilot=race.AutoDrive;
        keepStint=true;
        EndSession(); // Flush the old recording, records and lessons under the original conditions.
        conditions=next;
        ChooseRubber(SuggestedCompound);
        StartSession();
        CameraMode(cameraMode);
        PauseRace(true);
        waitForNeutral=selectedPad>=0;
        targets.Clear();
    }
    void WeatherPanel()
    {
        if(forecastOpen) { ForecastPanel(); return; }
        bool wet=race.Wetness>0;
        var size=new Vector2(704,wet?492:368);
        var panel=new Rect2((Size-size)/2,size);
        Register(new(Vector2.Zero,Size),()=>PreviewWeather(-1));
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+32,y=panel.Position.Y;
        Label("Change weather",x,y+40,23,Text,bold);
        Label($"{SkyLabel}   ·   {race.Compound}   ·   {trackTempC:F0} °C",x+472,y+41,14,Dim,bold,1,266);
        Button(new(x+488,y+21,152,38),"Weather plan",()=>OpenForecast(true),hint:"Timed slots or random rain and sunshine");
        Label("NEW SESSION",x,y+88,12,High,bold);
        Label(usingPad?"LB / RB   Weather     A   Select     B   Back":"← / →   Weather     Enter   Restart     Esc   Back",x+640,y+88,13,Dim,medium,1);
        for(int i=0;i<Conditions.Length;i++)
        {
            int choice=i;
            bool selected=i==weatherChoice;
            Button(new(x+i*162,y+108,154,42),Conditions[i],()=>PreviewWeather(choice),primary:selected,padDefault:selected);
        }
        bool ready=CanRestartWeather();
        bool blocked=!ready && (weatherChoice!=conditions || changingWeather);
        Label(blocked?"Pit lane too steep to launch in these conditions.":
            $"Fresh tyres   /   {SuggestedAt(SurfaceWater[weatherChoice])}    ·    {CarNames[ClassId]}    /    {PlanNames[(int)program]}",
            x,y+182,16,blocked?Warning:Text,bold);
        Line(x,y+206,x+640,y+206,Divider);
        Label("Restarting resets session times and puts you in the pit box, paused.",x,y+233,16,Text,medium);
        Label(runId.Length>0?"Run history keeps this run. Each weather setting has its own records.":
            "Recording is off. This run won't appear in Run history.",x,y+261,15,Dim,medium);
        Button(new(x,y+295,192,44),"Back",()=>PreviewWeather(-1));
        Button(new(x+208,y+295,432,44),ready?"Restart session   ·   "+Conditions[weatherChoice]:
            blocked?"Cannot restart":"Choose different weather",ready?RestartWeather:null,primary:ready);
        if(!wet) return;
        Line(x,y+358,x+640,y+358,Divider);
        Label("KEEP DRIVING",x,y+382,12,High,bold);
        Label($"Rain {race.Rainfall:P0}   ·   Track {race.TrackWetness:P0}   ·   At tyres {race.LocalWetness:P0}",
            x+640,y+382,14,Dim,medium,1);
        Label(clearingSky?"Bring the rain back over 30 seconds.":"Let the rain ease over 45 seconds as the sun comes out.",
            x,y+414,14,Text,medium);
        Label("Keep your tyres and position. Records and AI lessons pause.",x,y+441,14,Dim,medium);
        Button(new(x+442,y+403,198,49),clearingSky?"Bring back rain":"Let rain ease",ChangeSky);
    }

    void TyrePanel()
    {
        var panel=new Rect2((Size-new Vector2(704,556))/2,new(704,556));
        Register(panel);
        FloatBox(panel,16);
        Box(panel,Panel,16);
        float x=panel.Position.X+32,y=panel.Position.Y;
        Label("Tyres & weather",x,y+39,23,Text,bold);
        Label(CarNames[ClassId]+"    /    "+PlanNames[(int)program],x+596,y+39,15,Dim,bold,1);
        IconButton(new(x+607,y+21,36,36),"close",CancelDialog,"Back to garage  ·  Esc");
        Label("TRACK CONDITIONS",x,y+85,12,Dim,bold);
        Choice(new(x,y+100,640,40),Conditions,conditions,i=>{conditions=i;ChooseRubber(null);});
        Label("STARTING SET",x,y+173,12,Dim,bold);
        Label("Recommended    /    "+SuggestedCompound,x+640,y+173,14,Dim,bold,1);
        int row=0;
        foreach(var tyre in TyreOptions.For(carClass))
        {
            var (stripe,note)=tyre switch
            {
                TyreCompound.Soft=>("ff394c","Maximum dry grip for a short qualifying run"),
                TyreCompound.Medium=>("ffce32","Balanced pace and wear for push laps"),
                TyreCompound.Hard=>("ffffff","Long dry stints and lower wear"),
                TyreCompound.Intermediate=>("44df7b","Shallow grooves for drizzle and a damp line"),
                TyreCompound.Wet=>("378eff","Deep tread for standing water and heavy rain"),
                _=>("e3e9ee","All-purpose dry truck tyre")
            };
            bool active=SelectedCompound==tyre;
            var slot=new Rect2(x,y+190+row++*50,640,45);
            Register(slot,()=>ChooseRubber(tyre),pad:PadFocus.Item);
            Box(slot,active?Hover:Hot(slot)?Divider:Ink,8);
            float cy=slot.GetCenter().Y;
            if(active) Box(new(x,cy-13,4,26),High,2);
            DrawCircle(new(x+29,cy),16,new Color("141820"),true,-1,true);
            DrawArc(new(x+29,cy),11,0,Mathf.Tau,40,new Color(stripe),3,true);
            Label(tyre.ToString(),x+58,cy,16,Text,bold);
            Label(note,x+199,cy,14,Dim,medium);
            if(active) Label("FIT",x+621,cy,12,High,bold,1);
        }
        bool caution=SuggestedCompound!=SelectedCompound && wetness>0;
        Label(caution?"Reduced grip in these conditions. Consider "+SuggestedCompound+" tyres."
            :"Use the pit wall during a run to select the next set.",x,y+459,15,caution?Warning:Dim);
        Button(new(x,y+489,158,42),"Plan default",()=>ChooseRubber(null));
        Button(new(x+436,y+489,204,42),"Back to garage",CancelDialog,primary:true);
    }
}
