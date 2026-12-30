using Godot;
using System;

namespace TrackLab;

public partial class RaceCar
{
    // Existing panel UVs have x <= 4. A decal triangulates in the same mesh
    // and material as its parent. Values 10..18 encode three coachwork slots,
    // three helmet slots and a one- or two-digit number. Resolve per vertex.
    private const string MarkingShader = """
        uniform sampler2D marking_atlas : filter_linear_mipmap_anisotropic,repeat_disable;
        uniform vec4 race_marks=vec4(7.,-1.,-1.,-1.);
        uniform vec3 helmet_marks=vec3(-1.);
        vec3 mark_tile(vec2 uv) {
            float slot=floor(uv.x+.01)-10.;
            float id;
            if (slot < 3.) id=race_marks[int(slot)+1];
            else if (slot < 6.) id=helmet_marks[int(slot)-3];
            else if ((slot==8.)!=(race_marks.x<10.)) id=-1.;
            else id=154.+(slot==6.?floor(race_marks.x/10.):mod(race_marks.x,10.));
            vec2 tile=vec2(mod(id,8.),floor(id/8.));
            vec2 local=vec2(2.*(uv.x-10.-slot),uv.y>1.5?uv.y-2.:uv.y);
            if(slot>=6.) local.x=.5+(local.x-.5)*.24;
            return vec3((tile+mix(vec2(.0375),vec2(.9625),local))/vec2(8.,21.),id);
        }
        """;
    private Vector4 _raceMarks = new(7,-1,-1,-1);
    private Vector3 _helmetMarks = new(-1,-1,-1);

    public void SetMarkings(int number,int a,int b,int c,int ha,int hb,int hc)
    {
        static int Slot(int id) => id>=0 && id<SponsorMarks.Names.Length ? id : -1;
        var body=new Vector4(Math.Clamp(number,0,99),Slot(a),Slot(b),Slot(c));
        var head=new Vector3(Slot(ha),Slot(hb),Slot(hc));
        if(body==_raceMarks && head==_helmetMarks) return;
        _raceMarks=body;
        _helmetMarks=head;
        if(_paint.Shader!=null) ApplyMarkings();
    }

    private void ApplyMarkings()
    {
        _paint.SetShaderParameter("race_marks",_raceMarks);
        _paint.SetShaderParameter("helmet_marks",_helmetMarks);
    }

    internal sealed partial class Coachwork
    {
        public void Mark(int slot,Vector3 a,Vector3 b,Vector3 c,Vector3 d,
            float u0=0,float v0=0,float u1=1,float v1=1)
        {
            Quad(a,b,c,d,White);
            float left=10+slot+u0*.5f, right=10+slot+u1*.5f;
            _style[^6]=_style[^3]=new(left,v0);
            _style[^5]=new(right,v0);
            _style[^4]=_style[^2]=new(right,v1);
            _style[^1]=new(left,v1);
        }

        public void Badge(int slot,Vector3 p,Vector3 right,Vector3 down,float width,float height,bool window=false)
        {
            var x=right*(width*.5f);
            var y=down*(height*.5f);
            Mark(slot,p-x-y,p+x-y,p+x+y,p-x+y,0,window?2:0,1,window?3:1);
        }
    }

    // Metres in each vehicle's local frame. Both flanks read left-to-right.
    // The points follow the angled door skins, nose slopes and wing incidence.
    private void InstallMarkings(Coachwork m)
    {
        _paint.SetShaderParameter("marking_atlas",SponsorMarks.Texture(this));
        ApplyMarkings();
        void Sides(int slot,float x,float y,float z,float w,float h,float taper=0)
        {
            for(int s=-1;s<=1;s+=2)
                m.Badge(slot,new(s*x,y,z),new(-taper,0,-s),Vector3.Down,w,h);
        }
        void Top(Coachwork part,int slot,float y,float z,float w,float h,float slope=0) =>
            part.Badge(slot,new(0,y,z),Vector3.Right,new(0,slope,1),w,h);
        void Rear(Coachwork part,int slot,float y,float z,float w,float h) =>
            part.Badge(slot,new(0,y,z),Vector3.Right,Vector3.Down,w,h);
        switch(_model,_variant)
        {
            case (CarClass.MonsterTruck or CarClass.StadiumTruck,_):
                bool stadium=_model==CarClass.StadiumTruck;
                float x=stadium?1.10f:1.15f,y=stadium?1.04f:1.98f,z=stadium?2.28f:2.76f;
                var cab=OffRoadCabs[stadium?10:_variant];
                for(int s=-1;s<=1;s+=2)
                {
                    m.Box(s*x,y-.031f,0,.026f,.317f,1.016f,Ink);
                    m.Box(s*x,y-.211f,0,.023f,.034f,1.016f,Detail);
                }
                Sides(0,x+.015f,y-.031f,0,.911f,.274f);
                Rear(m.Rear,1,y+.055f,z+.055f,.923f,.277f);
                m.Front.Badge(2,new(0,y+.056f,-z-.085f),Vector3.Left,Vector3.Down,.61f,.189f);
                Number(m,new(0,cab.Height+.014f,(cab.Front+cab.Rear)/2),Vector3.Right,Vector3.Back,.407f);
                break;
            case (CarClass.FunCup,_):
                Sides(0,.666f,.594f,-.184f,.783f,.224f);
                Top(m.Rear,1,1.284f,1.804f,.566f,.162f,.069f);
                Top(m,2,.834f,-1.146f,.634f,.19f,.215f);
                for(int s=-1;s<=1;s+=2)
                    Number(m,new(.631f*s,1.035f,.461f),new(0,0,-s),new(s*.271f,-.97f,0),.191f,true);
                break;
            case (CarClass.ClioCup,_):
                Sides(0,.873f,.478f,-.187f,1.08f,.323f);
                Top(m,1,.778f,-1.401f,.768f,.246f,.148f);
                Rear(m,2,.659f,2.025f,.408f,.127f);
                Number(m,new(.364f,1.203f,1.79f),new(1,0,-.076f),new(0,-.682f,.731f),.146f,true);
                for(int s=-1;s<=1;s+=2)
                    Number(m,new(.73f*s,1.157f,.853f),new(0,0,-s),new(s*.288f,-.96f,0),.164f,true);
                break;
            case (CarClass.M2CS,_):
                Sides(0,.897f,.456f,-.124f,1.152f,.344f);
                Top(m.Rear,1,1.213f,2.057f,.687f,.206f,.16f);
                Top(m,2,.873f,-1.064f,.544f,.183f,.019f);
                Number(m,new(0,1.363f,.403f),Vector3.Right,new(0,.027f,1),.333f);
                for(int s=-1;s<=1;s+=2)
                    Number(m,new(.735f*s,1.089f,.781f),new(0,0,-s),new(s*.387f,-.922f,0),.181f,true);
                break;
            case (CarClass.Formula,0):
                Sides(0,.783f,.347f,.02f,.593f,.198f,-.052f);
                Top(m.Rear,1,.963f,2.263f,.725f,.219f);
                for(int s=-1;s<=1;s+=2)
                    m.Front.Badge(2,new(s*.991f,.225f,-2.401f),new(0,0,-s),Vector3.Down,.477f,.162f);
                break;
            case (CarClass.Formula,1):
                Sides(0,.399f,.405f,-.098f,.816f,.227f,.007f);
                Top(m.Rear,1,.837f,2.035f,.77f,.235f,.335f);
                Top(m,2,.713f,-.92f,.458f,.149f,.0806f);
                break;
            case (CarClass.Formula,2):
                Number(m,new(0,.462f,-1.47f),Vector3.Right,new(0,.109f,1),.212f);
                Sides(0,.857f,.263f,.302f,.712f,.17f,.092f);
                for(int s=-1;s<=1;s+=2)
                {
                    m.Badge(1,new(s*.522f,.530f,-.45f),new(0,-.2713f*s,-s),new(s,0,0),.467f,.154f);
                    var right=new Vector3(.753f,.263f*s,.207f*s).Normalized();
                    var down=right.Cross(Vector3.Up).Normalized();
                    var center=new Vector3(.4165f*s,.9295f,2.4505f)+down.Cross(right)*.032f;
                    m.Rear.Badge(2,center,right,down,.405f,.116f);
                }
                break;
            case (CarClass.GT,0):
                Sides(0,.958f,.424f,-.301f,1.228f,.355f,-.0194f);
                Top(m,1,.773f,-1.475f,.899f,.303f,.071f);
                Top(m.Rear,2,1.246f,2.124f,.652f,.205f);
                break;
            case (CarClass.GT,1):
                Sides(0,.908f,.508f,.045f,1.234f,.346f);
                Sides(1,.919f,.226f,-.347f,.632f,.119f);
                Rear(m,2,.646f,2.301f,.551f,.125f);
                break;
            case (CarClass.GT,2):
                Number(m,new(0,.463f,-1.646f),Vector3.Right,new(0,.152f,1),.308f);
                Top(m.Rear,0,1.08f,2.032f,1.03f,.321f);
                Sides(1,.976f,.224f,.326f,.575f,.139f,.015f);
                for(int s=-1;s<=1;s+=2)
                    m.Rear.Badge(2,new(s*.981f,1.018f,2.077f),new(0,0,-s),Vector3.Down,.49f,.165f);
                break;
            case (CarClass.Truck,0):
                Sides(0,1.207f,.664f,.144f,1.876f,.61f);
                Top(m.Rear,1,1.391f,2.53f,.938f,.292f);
                Rear(m,2,.478f,2.868f,.555f,.167f);
                break;
            case (CarClass.Truck,1):
                Sides(0,1.009f,1.082f,-.155f,1.323f,.439f,.0093f);
                Rear(m.Rear,1,.538f,2.836f,1.03f,.304f);
                Sides(2,1.196f,1.113f,1.813f,.444f,.113f);
                break;
            case (CarClass.Truck,2):
                Number(m,new(0,2.917f,-.454f),Vector3.Right,new(0,-.011f,1),.419f);
                Sides(0,1.211f,.666f,-.302f,1.416f,.459f);
                Top(m.Rear,1,1.826f,2.513f,1.16f,.367f);
                Rear(m,2,.588f,2.887f,.82f,.249f);
                break;
        }
    }
}
