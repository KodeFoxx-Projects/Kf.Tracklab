using System;
using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    // The operator keeps one glove over the keyboard while listening on
    // the headset. Use the same desk height and local axes as the equipment.
    internal void UseComputer(float seconds,bool speaking)
    {
        Gesture(seconds,speaking);
        float tap=MathF.Sin(seconds*15);
        var keyboard=new Vector3(-.14f+.065f*MathF.Sin(seconds*2),1.095f+.012f*tap,-.42f);
        SolveLimb(leftHand,rigSpace.AffineInverse()*keyboard);
        if(listen<1)
        {
            var mouse=rigSpace.AffineInverse()*new Vector3(.26f,1.10f,-.41f+.032f*MathF.Cos(seconds*2));
            SolveLimb(rightHand,mouse,1-Mathf.SmoothStep(0,.35f,listen));
        }
    }
}

public partial class RaceCar
{
    internal Transform3D ServiceBay { get; set; }

    internal void StaffGarage(int side,bool low,float offset,int tick,bool speaking)
    {
        var bay=ServiceBay.Origin;
        if(Position.DistanceSquaredTo(bay)>135*135 && GetViewport().GetCamera3D() is {} camera
            && camera.GlobalPosition.DistanceSquaredTo(bay)>135*135)
        {
            if(_service?.PitWall.Visible==true) _service.PitWall.Hide();
            return;
        }
        GetTeam(low).Monitor(side,offset,tick,speaking);
    }

    sealed partial class ServiceTeam
    {
        public readonly Node3D PitWall=new(){ Name="PitWall",TopLevel=true,Visible=false };
        readonly MeshInstance3D desk=Workstation();
        int lastUpdate=-1;

        public void Monitor(int side,float offset,int tick,bool speaking)
        {
            if(lastUpdate<0)
            {
                PitWall.Transform=car.ServiceBay;
                engineer.Position=new(side*(15.45f-offset),0,-.8f);
                engineer.Rotation=new(0,side*Mathf.Pi/2,0);
                analyst.Position=new(side*(15.53f-offset),0,1.56f);
                analyst.Rotation=new(0,-side*.60f,0);
                desk.Transform=analyst.Transform;
                Dress(engineer);
                Dress(analyst);
            }
            if(PitWall.Visible && tick>=lastUpdate && tick-lastUpdate<4) return;
            PitWall.Show();
            lastUpdate=tick;
            engineer.Gesture(tick/120f,speaking);
            analyst.UseComputer(tick/120f,speaking);
        }

        // A single mesh for the rolling console, keyboard and timing display.
        static MeshInstance3D Workstation()
        {
            var desk=new Coachwork();
            const uint steel=0x9ca9b5,rail=0x354250,black=0x18202b,cyan=0x2ad9e2;
            desk.Box(0,.995f,-.585f,1.30f,.065f,.64f,steel);
            desk.Box(0,.953f,-.585f,1.31f,.032f,.65f,rail);
            desk.Box(0,.19f,-.61f,1.19f,.065f,.49f,rail);
            desk.Box(-.35f,.48f,-.62f,.35f,.53f,.44f,black);
            desk.Box(-.35f,.68f,-.395f,.26f,.018f,.016f,cyan);
            for(int i=-1;i<=1;i+=2)
            {
                desk.Box(i*.55f,.52f,-.61f,.07f,.88f,.40f,rail);
                for(int j=-1;j<=1;j+=2)
                    desk.Beam(new(i*.55f-.04f,.074f,-.61f+j*.15f),
                        new(i*.55f+.04f,.074f,-.61f+j*.15f),.074f,black);
            }
            desk.Box(-.08f,1.045f,-.42f,.44f,.035f,.17f,black);
            for(int row=0;row<4;row++)
                for(int key=0;key<11;key++)
                    desk.Box(-.25f+key*.034f,1.066f,-.36f-row*.04f,.029f,.01f,.026f,steel);
            desk.Box(.26f,1.056f,-.41f,.085f,.06f,.135f,black);
            desk.Box(0,1.21f,-.80f,.074f,.35f,.052f,steel);
            desk.Box(0,1.49f,-.77f,1.12f,.56f,.06f,black);
            desk.Box(0,1.49f,-.734f,1.06f,.50f,.015f,0x102e45);
            desk.Box(0,1.70f,-.72f,1.02f,.022f,.008f,cyan);
            for(int i=0;i<8;i++)
            {
                float y=1.64f-.047f*i;
                desk.Box(-.46f,y,-.72f,.06f,.023f,.008f,i==1?0xffae28u:cyan);
                desk.Box(-.29f,y,-.72f,.19f,.015f,.008f,0xe5faff);
                desk.Box(-.093f,y,-.72f,.11f,.015f,.008f,i%3==0?0xffae28u:0x72ffa3u);
            }
            for(int i=0;i<24;i++)
            {
                float h=.075f+.23f*MathF.Abs(MathF.Sin(i*.21f));
                desk.Box(.03f+i*.02f,1.29f+h*.5f,-.72f,.014f,h,.008f,i<14?cyan:0xf8c34cu);
            }
            return new MeshInstance3D { Name="Workstation", Mesh=desk.Mesh(),
                MaterialOverride=new StandardMaterial3D { VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled,
                    ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded } };
        }
    }
}
