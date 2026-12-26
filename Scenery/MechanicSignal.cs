using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    MeshInstance3D? signalPole;
    MeshInstance3D paddle=null!,stripe=null!,arrow=null!;
    StandardMaterial3D signalPaint=null!;
    bool? released;

    void MakeSignal()
    {
        signalPole=new MeshInstance3D { Name="PitPole", Mesh=new CylinderMesh {
            TopRadius=.024f,BottomRadius=.024f,Height=3,RadialSegments=8,Rings=1,
            Material=new StandardMaterial3D { AlbedoColor=new Color("cdd2d7"), Metallic=.4f } } };
        AddChild(signalPole);
        signalPaint=new StandardMaterial3D { ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded };
        paddle=new MeshInstance3D { Name="PitSignal", Rotation=new(Mathf.Pi/2,0,0),
            Mesh=new CylinderMesh { TopRadius=.33f,BottomRadius=.33f,Height=.06f,
                RadialSegments=36,Rings=1,Material=signalPaint } };
        AddChild(paddle);
        // The white mark reads on either face, even when colour is hard to see.
        var bar=new BoxMesh { Size=new(.43f,.074f,.095f),
            Material=new StandardMaterial3D { ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded } };
        stripe=new MeshInstance3D { Mesh=bar };
        arrow=new MeshInstance3D { Mesh=bar };
        paddle.AddChild(stripe);
        paddle.AddChild(arrow);
    }

    // Local -Z faces the approaching driver. Rotate the shaft about the grip,
    // keeping the disc upright and both hands attached on either side of the lane.
    internal void Signal(float go,int pitSide,float carry=0,float parked=0)
    {
        if(signalPole==null) MakeSignal();
        float angle=Mathf.Lerp(.04f+1.09f*go,Mathf.Pi/2,carry);
        // Tip the long pole forward before walking under the garage lintel.
        signalPole!.Basis=new Basis(Vector3.Right,-1.03f*carry*(1-parked))*
            new Basis(Vector3.Back,pitSide*(Mathf.Pi/2-angle));
        var axis=signalPole.Basis.Y;
        var grip=new Vector3(-pitSide*.15f*go,Stature*(.73f+.07f*go-.12f*carry),-.36f);
        // Slide the shaft through the palms as it comes upright. Set the
        // butt on the floor before the disc reaches the garage ceiling.
        float slide=parked>0?(grip.Y/axis.Y-.36f)*parked*(2-parked):0;
        signalPole.Position=grip+axis*(1.14f-slide);
        paddle.Position=grip+axis*(2.64f-slide);
        var hand=axis*(pitSide*.153f);
        var local=rigSpace.AffineInverse();
        Hold(local*(grip+hand),local*(grip-hand),1);

        bool clear=go>=.999f;
        if(released==clear) return;
        released=clear;
        signalPaint.AlbedoColor=clear?new Color("00995c"):new Color("e31e2f");
        arrow.Visible=clear;
        stripe.Scale=new(clear?.72f:1,1,1);
        stripe.Position=clear?new(-.1f,0,0):Vector3.Zero;
        stripe.Rotation=clear?new(0,.71f,0):Vector3.Zero;
        arrow.Scale=stripe.Scale;
        arrow.Position=-stripe.Position;
        arrow.Rotation=-stripe.Rotation;
    }
}
