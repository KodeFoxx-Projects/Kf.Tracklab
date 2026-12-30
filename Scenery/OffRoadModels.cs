using System;
using Godot;

namespace TrackLab;

public partial class RaceCar
{
    // The glass and cage meet the rails of the single-surface Blender shell.
    // Last entry is the stadium chassis, with a shorter deck and independent travel.
    private readonly record struct TruckCab(string Asset,float Front,float Rear,float Height,float Cap,float NoseDrop);
    private static readonly TruckCab[] OffRoadCabs =
    [
        new("Ridgeback",-.56f,.64f,3.36f,.87f,.055f),
        new("Nightjar",-.35f,2.30f,3.31f,.80f,.18f),
        new("Breakwater",-.44f,.86f,3.20f,.77f,.14f),
        new("Firewatch",-.67f,1.17f,3.42f,.91f,.04f),
        new("Copperhead",-.29f,.59f,3.24f,.74f,.12f),
        new("Icebreaker",-.64f,1.45f,3.38f,.89f,.08f),
        new("Sandcat",-.40f,.53f,3.29f,.76f,.21f),
        new("Thunderhead",-.30f,1.06f,3.19f,.79f,.18f),
        new("Sawtooth",-.72f,.62f,3.43f,.86f,.04f),
        new("WildComet",-.36f,.76f,3.22f,.75f,.16f),
        new("ApexRunner",-.38f,.59f,2.12f,.72f,.11f)
    ];
    private static readonly SkinMesh?[] OffRoadSkins=new SkinMesh?[OffRoadCabs.Length];

    internal sealed partial class Coachwork
    {
        internal bool ImportOffRoad(int index) => AppendSkin(OffRoadSkins[index]??=
            ReadSkin($"res://Assets/Trucks/{OffRoadCabs[index].Asset}.glb"),Vector2.Down);
    }

    private void OffRoadTruck(Coachwork m,int index)
    {
        var cab=OffRoadCabs[index];
        bool stadium=_model==CarClass.StadiumTruck;
        float belt=stadium?1.47f:2.48f, end=stadium?2.28f:2.76f, at=stadium?.84f:.94f;
        float apron=stadium?1.04f:1.98f, hinge=stadium?.89f:.98f;
        float lid=cab.Height-.09f;
        if(!m.ImportOffRoad(index))
        {
            // The editor can construct a preview before its first asset import.
            m.Box(0,belt-.066f,0,2.1f,.132f,2*end,Red);
            m.Box(0,cab.Height-.05f,(cab.Front+cab.Rear)/2,2*cab.Cap,.1f,cab.Rear-cab.Front,Red);
        }
        float back=cab.Rear+.18f;
        m.Windows.Loft(0,Glass,new(-at,2*hinge,belt-.045f,belt+.015f),
            new(cab.Front,2*hinge,belt-.045f,lid,cab.Cap/hinge),
            new(cab.Rear,2*hinge,belt-.045f,lid,cab.Cap/hinge),
            new(back,2*hinge,belt-.045f,belt+.015f));
        m.Box(0,belt-.055f,0,1.81f,.104f,1.22f,Black);
        // A detachable nose and tail, with independent lamp anchors for the damage system.
        m.Front.Box(0,apron+.052f,-end,1.52f,.382f,.102f,Black);
        m.Front.Box(0,apron+.053f,-end-.055f,1.36f,.268f,.026f,Carbon);
        if(index is 0 or 4 or 8)
            for(int i=-5;i<=5;i++)
                m.Front.Box(i*.113f,apron+.057f,-end-.074f,.017f,.226f,.017f,Alloy);
        else
            for(int i=-2;i<=2;i++)
                m.Front.Box(0,apron+.057f+i*.05f,-end-.074f,1.321f,.021f,.017f,i==0?Detail:Ink);
        m.Front.Box(0,apron-.157f,-end,1.66f,.077f,.126f,Detail);
        m.Rear.Box(0,apron+.052f,end,1.92f,.42f,.104f,Red);
        m.Rear.Box(0,apron-.157f,end,1.84f,.069f,.137f,Ink);
        for(int s=-1;s<=1;s+=2)
        {
            m.Beam(new(s*hinge,belt-.017f,-at),new(s*cab.Cap,lid,cab.Front),.05f,Red);
            m.Beam(new(s*hinge,belt-.017f,back),new(s*cab.Cap,lid,cab.Rear),.084f,Red);
            m.Beam(new(s*hinge,belt-.018f,.342f),new(s*cab.Cap,lid,.342f),.034f,Black);
            m.Beam(new(s*hinge,belt,-at),new(s*hinge,belt,back),.031f,Carbon);
            var mirror=m.Mirror(s);
            float glassZ=stadium?-.81f:-1.08f;
            mirror.Beam(new(s*hinge,belt,-at),new(s*1.065f,belt+.155f,glassZ-.05f),.022f,Black);
            mirror.Box(s*1.076f,belt+.163f,glassZ-.044f,.142f,.119f,.079f,Detail);
            mirror.Box(s*1.076f,belt+.163f,glassZ,.126f,.099f,.012f,Glass);
            // Underslung recovery hoops give the panel crew a handhold
            // below the elevated bumper while the vehicle is on jacks.
            if(!stadium)
            {
                for(int endSign=-1;endSign<=1;endSign+=2)
                {
                    var panel=endSign<0?m.Front:m.Rear;
                    float z=endSign*(end+.045f);
                    for(int edge=-1;edge<=1;edge+=2)
                        panel.Beam(new(s*.55f+edge*.18f,apron-.15f,z),
                            new(s*.55f+edge*.18f,apron-.55f,z),.034f,Alloy);
                    panel.Beam(new(s*.55f-.18f,apron-.55f,z),new(s*.55f+.18f,apron-.55f,z),.037f,Detail);
                }
            }
            m.Front.Box(s*.884f,apron+.096f,-end,.407f,.232f,.113f,Ink);
            if(index is 0 or 1 or 4 or 8)
                for(int j=0;j<2;j++)
                {
                    float x=s*(.794f+.175f*j);
                    m.Front.Beam(new(x,apron+.096f,-end-.052f),new(x,apron+.096f,-end-.077f),.077f,Light,14);
                }
            else
                m.Front.Beam(new(s*.714f,apron+.072f,-end-.067f),
                    new(s*1.052f,apron+.15f,-end-.067f),.029f,.065f,Light);
            m.Rear.Box(s*.881f,apron+.09f,end+.059f,.125f,.23f,.028f,Brake);
            m.Rear.Box(s*.716f,apron+.101f,end+.058f,.17f,.057f,.02f,Brake);
            m.Beam(new(s*.394f,apron-.285f,end-.61f),new(s*.394f,apron-.24f,end+.051f),.076f,Alloy,12);
            m.Beam(new(s*.394f,apron-.24f,end+.046f),new(s*.394f,apron-.24f,end+.059f),.059f,Black,12);
            // Tubular rails and triangulation stay on the chassis as the hubs travel.
            float rail=stadium?.54f:1.055f, cross=stadium?.37f:.415f;
            m.Beam(new(s*cross,rail,-.83f),new(s*cross,rail,.83f),.069f,Secondary);
            for(int j=-1;j<=1;j+=2)
            {
                m.Beam(new(s*cross,rail,j*.80f),new(s*.31f,apron,j*end),.062f,Ink);
                m.Beam(new(s*cross,rail,j*.76f),new(s*.56f,belt-.17f,j*.28f),.046f,Detail);
                if(s>0) m.Beam(new(cross,rail,j*.76f),new(-cross,rail,j*.76f),.052f,Carbon);
            }
            BonnetMarks(m,index,s,cab,belt,end);
            TrimOffRoad(m,index,s,cab,belt);
        }
        for(int i=0;i<4;i++) LongTravel(m.Linkage(i),i,stadium);
    }

    // Mirrored paint panels follow the Blender bonnet camber. Retain the
    // selected two accent colours with every player-defined paint scheme.
    private static void BonnetMarks(Coachwork m,int index,int s,TruckCab cab,float belt,float length)
    {
        Vector3 At(float x,float z)=>new(s*x,belt+.007f-cab.NoseDrop*
            MathF.Pow((z-.70f)/(length-.70f),1.45f),-z);
        void Stroke(float x,float z,float endX,float endZ,float width,uint color)
        {
            for(int k=0;k<4;k++)
            {
                float a=k*.25f,b=a+.25f;
                float p=Mathf.Lerp(x,endX,a),q=Mathf.Lerp(x,endX,b);
                float head=Mathf.Lerp(z,endZ,a),tail=Mathf.Lerp(z,endZ,b);
                m.Quad(At(p,head),At(p+width,head),At(q+width,tail),At(q,tail),color);
            }
        }
        switch(index)
        {
            case 0:
                Stroke(.26f,1.06f,.26f,2.57f,.19f,Secondary);
                Stroke(.49f,1.06f,.49f,2.57f,.046f,Detail);
                break;
            case 1:
                for(int i=0;i<4;i++) Stroke(.461f,1.08f+i*.265f,.015f,1.58f+i*.265f,.131f,i==3?Detail:Secondary);
                break;
            case 2:
                Stroke(.04f,1.08f,.48f,2.56f,.143f,Secondary);
                Stroke(.019f,1.36f,.369f,2.56f,.042f,Detail);
                break;
            case 3:
                for(int i=0;i<3;i++) Stroke(0,1.28f+i*.43f,.481f,1.04f+i*.43f,.138f,Secondary);
                break;
            case 4:
                Stroke(.366f,1.14f,.476f,2.56f,.09f,Detail);
                break;
            case 5:
                Stroke(.32f,1.13f,.051f,2.13f,.234f,Secondary);
                Stroke(.051f,2.13f,.199f,2.55f,.234f,Secondary);
                break;
            case 6:
                for(int i=0;i<5;i++) Stroke(.14f,1.18f+i*.237f,.46f,1.06f+i*.237f,.165f,Ink);
                break;
            case 7:
                Stroke(.383f,1.06f,.046f,1.89f,.17f,Detail);
                Stroke(.046f,1.89f,.283f,2.53f,.17f,Detail);
                break;
            case 8:
                for(int i=0;i<3;i++) Stroke(.107f,1.09f+i*.39f,.39f,1.52f+i*.39f,.219f,Carbon);
                break;
            case 9:
                for(int i=0;i<3;i++) Stroke(.04f+i*.22f,1.12f,.05f+i*.121f,2.54f,.064f,i==1?Secondary:Detail);
                break;
            case 10:
                Stroke(.196f,.94f,.011f,2.11f,.312f,Secondary);
                Stroke(.56f,.94f,.375f,2.11f,.065f,Detail);
                break;
        }
    }

    // Pivot geometry uses the four detachable link panels. No extra draw per shock.
    private void LongTravel(Coachwork m,int index,bool stadium)
    {
        var hub=_wheelStates[index].Seat;
        int s=Math.Sign(hub.X);
        float z=hub.Z, top=stadium?1.39f:2.33f, arm=stadium?.69f:.65f;
        var low=new Vector3(s*arm,hub.Y,z);
        m.Beam(new(0,hub.Y,z),hub,stadium?.052f:.092f,Carbon,10);
        m.Beam(new(0,hub.Y,z),new(.185f*s,hub.Y,z),stadium?.10f:.16f,Ink,10);
        for(int j=-1;j<=1;j+=2)
        {
            var start=low+new Vector3(0,0,.089f*j);
            var end=new Vector3(s*.416f,top,z*.859f+j*.124f);
            var join=start.Lerp(end,.432f);
            m.Beam(start,join,stadium?.024f:.035f,Alloy);
            m.Beam(join,end,stadium?.047f:.068f,Detail);
            for(int k=0;k<3;k++)
                m.Beam(join.Lerp(end,.12f+.32f*k),join.Lerp(end,.17f+.32f*k),stadium?.052f:.077f,Carbon);
            m.Beam(start,new(s*.311f,top-.12f,z*.59f+j*.21f),stadium?.029f:.04f,Secondary);
        }
    }

    private Transform3D LinkPose(int index,Transform3D chassis)
    {
        // Hold the lower pickup at the hub. The upper mount follows the sprung
        // frame exactly under pitch, roll and heave, including recorded poses.
        var seat=_wheelStates[index].Seat;
        var hub=_wheelStates[index].Detached?seat:_wheels[index].Position;
        float top=_model==CarClass.StadiumTruck?1.39f:2.33f;
        var basis=chassis.Basis;
        basis.Y+=(chassis*seat-hub)/(top-seat.Y);
        return new(basis,hub-basis*seat);
    }

    private static void OffRoadTread(Coachwork m,float radius,float edge,bool torn,bool stadium)
    {
        // Raised chevron bars meet the nominal contact radius. They are part
        // of the rotating wheel, so a detached casing never leaves bars behind.
        Vector3 Point(float x,float r,float a)=>new(x,radius*r*MathF.Cos(a),radius*r*MathF.Sin(a));
        int count=stadium?32:20;
        for(int s=-1;s<=1;s+=2)
        {
            if(!torn) for(int i=0;i<count;i++)
            {
                float a=MathF.Tau*(i+(s<0?.29f:0))/count;
                float b=a+(stadium?.124f:.30f), span=stadium?.092f:.133f;
                float x=s*edge*.028f, y=s*edge*.966f;
                var p=Point(x,1,a); var q=Point(x,1,a+span);
                var u=Point(y,.992f,b); var v=Point(y,.992f,b+span);
                var l=Point(x,.913f,a); var r=Point(x,.913f,a+span);
                var k=Point(y,.913f,b); var t=Point(y,.913f,b+span);
                m.Quad(p,q,v,u,Rubber);
                m.Quad(p,l,k,u,Rubber); m.Quad(q,r,t,v,Rubber);
                m.Quad(p,q,r,l,Rubber); m.Quad(u,v,t,k,Rubber);
            }
            float face=s*(edge-.004f);
            for(int i=0;i<16;i++)
            {
                float a=i*MathF.Tau/16,b=(i+1)*MathF.Tau/16;
                m.Quad(Point(face,.626f,a),Point(face,.626f,b),Point(face,.55f,b),Point(face,.55f,a),Detail);
                m.Beam(Point(face,.59f,a),Point(face+s*.009f,.59f,a),radius*.017f,Alloy,5);
                if(i%2==0)
                    m.Quad(Point(face,.145f,a-.241f),Point(face,.145f,a+.241f),
                        Point(face,.57f,a+.183f),Point(face,.57f,a-.035f),Secondary);
            }
        }
    }

    private static void TrimOffRoad(Coachwork m,int index,int s,TruckCab cab,float belt)
    {
        float h=cab.Height;
        void Bar(float x,float y,float z,float x2,float y2,float z2,float radius,uint colour)=>
            m.Beam(new(s*x,y,z),new(s*x2,y2,z2),radius,colour);
        switch(index)
        {
            case 0: // Classic open bed with a polished double roll bar and driving lamps.
                for(int i=0;i<2;i++)
                {
                    float z=.95f+.16f*i;
                    Bar(.83f,belt,z,.79f,h-.04f,z,.053f,Alloy);
                    Bar(.79f,h-.04f,z,0,h-.04f,z,.053f,Alloy);
                    Bar(.79f,h-.04f,z,.83f,belt,z+1,.041f,Alloy);
                    Bar(.24f+.46f*i,h+.081f,1,.24f+.46f*i,h+.081f,.895f,.105f,Black);
                    Bar(.24f+.46f*i,h+.081f,.895f,.24f+.46f*i,h+.081f,.88f,.084f,Light);
                }
                m.Box(s*.95f,belt+.046f,1.67f,.138f,.168f,2.09f,Red);
                break;
            case 1: // Long blacked-out panel wagon with an ascending feather motif.
                m.Loft(s*.894f,Ink,new(.42f,.25f,belt-.067f,h-.102f),
                    new(2.28f,.254f,belt-.047f,h-.095f),new(2.52f,.18f,belt-.06f,belt+.03f));
                for(int i=0;i<5;i++)
                    Bar(1.026f,belt+.09f,.53f+i*.29f,1.026f,h-.32f+i*.035f,.90f+i*.29f,.037f,i==0?Detail:Secondary);
                m.Box(s*.678f,h-.01f,2.322f,.239f,.119f,.47f,Detail);
                break;
            case 2: // Twin scalloped spray rails sweep into high stern fins.
                m.Loft(s*.84f,Secondary,new(.72f,.21f,belt-.06f,belt+.09f),
                    new(1.76f,.30f,belt-.08f,h-.24f),new(2.59f,.104f,belt-.06f,h+.065f));
                Bar(.84f,h-.23f,1.78f,.84f,h+.074f,2.59f,.038f,Detail);
                break;
            case 3: // Utility canopy, roller shutters and amber rescue bar.
                m.Box(s*.506f,belt+.318f,1.96f,1.013f,.74f,1.44f,Red);
                m.Box(s*1.021f,belt+.35f,1.97f,.024f,.50f,1.23f,Alloy);
                for(int j=0;j<6;j++) m.Box(s*1.04f,belt+.155f+j*.077f,1.97f,.019f,.012f,1.21f,Carbon);
                m.Box(s*.373f,h+.048f,-.255f,.748f,.103f,.21f,Black);
                m.Box(s*.526f,h+.119f,-.255f,.389f,.109f,.187f,0xff9730);
                break;
            case 4: // Polished stacks and a narrow, louvred central blower.
                Bar(.95f,belt,.94f,.95f,h+.27f,.94f,.098f,Alloy);
                Bar(.95f,h+.26f,.94f,.95f,h+.34f,1.08f,.098f,Alloy);
                Bar(.95f,h+.34f,1.08f,.95f,h+.35f,1.093f,.083f,Black);
                m.Box(s*.142f,belt+.091f,-1.69f,.286f,.235f,.68f,Alloy);
                m.Box(s*.14f,belt+.106f,-2.039f,.226f,.127f,.03f,Ink);
                break;
            case 5: // Slatted rear armour and a faceted, snow-deflecting nose.
                for(int j=0;j<4;j++) Bar(.975f,belt+.043f+j*.151f,.48f,.975f,belt+.106f+j*.151f,1.39f,.052f,Alloy);
                m.Front.Beam(new(0,1.94f,-2.825f),new(s*.983f,1.78f,-2.67f),.083f,.28f,Secondary);
                Bar(.85f,h,.17f,.85f,h,1.32f,.048f,Carbon);
                break;
            case 6: // Exposed cross-braced desert cage and twin snorkels.
            case 10:
                float tail=index==6?2.53f:2.11f;
                Bar(cab.Cap,h-.07f,.47f,.88f,belt,tail,.047f,Ink);
                Bar(cab.Cap,h-.07f,.47f,-.87f,belt,tail,.038f,Detail);
                Bar(.89f,belt,.91f,.89f,h-.18f,1.11f,.083f,Carbon);
                Bar(.89f,h-.18f,1.11f,.89f,h-.15f,.94f,.083f,Ink);
                if(index==10)
                {
                    m.Rear.Box(s*.52f,belt+.017f,2.14f,1.042f,.093f,.205f,Secondary);
                    m.Box(s*.44f,h+.042f,-.08f,.12f,.105f,.76f,Detail);
                }
                break;
            case 7: // Smooth flying buttresses and a full-span race wing.
                m.Loft(s*.71f,Red,new(.90f,.24f,belt-.044f,h-.058f),
                    new(1.88f,.433f,belt-.029f,belt+.368f),new(2.38f,.23f,belt-.035f,belt+.195f));
                m.Rear.Box(s*.704f,belt+.279f,2.42f,.064f,.431f,.279f,Ink);
                m.Rear.Box(s*.603f,belt+.502f,2.43f,1.208f,.081f,.466f,Secondary);
                break;
            case 8: // Forestry load rack with a serrated cab guard.
                for(int j=0;j<4;j++)
                    Bar(.93f,belt,.83f+j*.554f,.93f,h+.015f-j*.109f,.83f+j*.554f,.052f,Detail);
                Bar(.93f,h-.11f,.79f,.93f,h-.44f,2.56f,.059f,Carbon);
                for(int j=0;j<4;j++) Bar(.12f+j*.211f,belt,.814f,.12f+j*.211f,h,.814f,.043f,Carbon);
                m.Box(s*.49f,h+.03f,.823f,.984f,.085f,.19f,Secondary);
                break;
            case 9: // Swept air inlets and turbine cowls with split tail planes.
                m.Loft(s*.601f,Secondary,new(.65f,.364f,belt-.04f,belt+.13f),
                    new(1.34f,.661f,belt-.034f,h-.147f),new(2.62f,.499f,belt+.06f,h-.193f));
                Bar(.601f,h-.378f,2.55f,.601f,h-.378f,2.72f,.191f,Alloy);
                Bar(.601f,h-.378f,2.71f,.601f,h-.378f,2.73f,.153f,Ink);
                Bar(.62f,h-.15f,1.7f,1.21f,h+.102f,2.57f,.079f,Detail);
                break;
        }
    }
}
