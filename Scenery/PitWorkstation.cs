using System;
using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    // The operator keeps one hand over the keyboard while listening on
    // the headset. Use the same desk height and local axes as the equipment.
    internal void UseComputer(float seconds,bool speaking)
    {
        Gesture(seconds,speaking);
        float phase=seconds+member*.37f;
        float tap=MathF.Sin(phase*15);
        var keyboard=new Vector3(-.14f+.065f*MathF.Sin(phase*2),1.095f+.012f*tap,-.42f);
        SolveLimb(leftHand,rigSpace.AffineInverse()*keyboard);
        if(listen<1)
        {
            var mouse=rigSpace.AffineInverse()*new Vector3(.26f,1.10f,-.41f+.032f*MathF.Cos(phase*2));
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

    internal void UpdateGarageScreens(Layout layout,RaceLine? guide,HotLap race,int tick)
    {
        if(_service==null || !_service.PitWall.Visible || GetViewport().GetCamera3D() is not {} camera ||
            camera.GlobalPosition.DistanceSquaredTo(ServiceBay.Origin)>36*36) return;
        _service.UpdateScreens(layout,guide,race,tick);
    }

    sealed partial class ServiceTeam
    {
        public readonly Node3D PitWall=new(){ Name="PitWall",TopLevel=true,Visible=false };
        readonly MeshInstance3D desk=Workstation(true);
        MeshInstance3D? engineerDesk;
        GarageScreen? screens;
        int lastUpdate=-1;

        public void UpdateScreens(Layout layout,RaceLine? guide,HotLap race,int tick)
        {
            if(!desk.Visible || engineerDesk==null || layout.Road.Length<2) return;
            screens??=new GarageScreen(desk,engineerDesk);
            screens.Update(layout,guide,race,tick);
        }

        public void Monitor(int side,float offset,int tick,bool speaking)
        {
            if(lastUpdate<0 || tick<lastUpdate || PitWall.Transform!=car.ServiceBay)
            {
                PitWall.Transform=car.ServiceBay;
                // Between the returning crew and the two fixed benches.
                engineer.Position=new(side*(14.8f-offset),0,-1.03f);
                analyst.Position=new(side*(14.8f-offset),0,1.02f);
                engineer.Rotation=analyst.Rotation=new(0,-side*Mathf.Pi/2,0);
                desk.Transform=analyst.Transform;
                if(engineerDesk==null)
                {
                    // The repair sequence stows the entire workstation.
                    engineerDesk=Workstation(false);
                    desk.AddChild(engineerDesk);
                }
                engineerDesk.Transform=desk.Transform.AffineInverse()*engineer.Transform;
                Dress(engineer);
                Dress(analyst);
            }
            if(PitWall.Visible && tick>=lastUpdate && tick-lastUpdate<4) return;
            PitWall.Show();
            lastUpdate=tick;
            engineer.UseComputer(tick/120f,speaking);
            analyst.UseComputer(tick/120f,false);
        }

        static MeshInstance3D Workstation(bool large)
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
            var size=GarageScreen.Size(large);
            float y=GarageScreen.Height(large);
            desk.Box(0,y,-.77f,size.X+.06f,size.Y+.06f,.06f,black);
            desk.Box(0,y,-.737f,size.X,size.Y,.008f,0x102e45);
            desk.Box(0,y-size.Y*.5f-.014f,-.735f,.09f,.009f,.009f,cyan);
            return new MeshInstance3D { Name=large?"Workstation":"EngineerStation", Mesh=desk.Mesh(),
                MaterialOverride=new StandardMaterial3D { VertexColorUseAsAlbedo=true,CullMode=BaseMaterial3D.CullModeEnum.Disabled,
                    ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded } };
        }
    }
}
