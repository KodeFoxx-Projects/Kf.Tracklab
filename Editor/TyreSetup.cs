using Godot;
using System;

namespace TrackLab;

public partial class Studio
{
    static readonly string[] Conditions=["Dry","Drizzle","Damp","Heavy rain"];
    static readonly float[] SurfaceWater=[0,.2f,.45f,1];
    int conditions;
    float wetness=>tvTest || practice!=null ? 0 : SurfaceWater[conditions];
    TyreCompound? selectedTyres;
    bool explicitTyres=>selectedTyres.HasValue;
    TyreCompound DryCompound=>program==RunPlan.Qualifying && carClass!=CarClass.Truck
        ? TyreCompound.Soft : TyreOptions.Default(carClass);
    TyreCompound SuggestedCompound=>wetness switch
    {
        >=.75f=>TyreCompound.Wet,
        >0 when carClass==CarClass.Formula=>TyreCompound.Intermediate,
        >=.4f=>TyreCompound.Wet,
        _=>DryCompound
    };
    TyreCompound SelectedCompound=>tvTest || practice!=null ? TyreOptions.Default(carClass)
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
