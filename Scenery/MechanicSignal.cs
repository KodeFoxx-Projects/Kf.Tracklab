using Godot;

namespace TrackLab;

internal partial class Mechanic
{
    MeshInstance3D? signalPole;
    MeshInstance3D paddle=null!,stopFace=null!,goFace=null!;

    void MakeSignal()
    {
        signalPole=new MeshInstance3D { Name="PitPole", Mesh=new CylinderMesh {
            TopRadius=.024f,BottomRadius=.024f,Height=3,RadialSegments=8,Rings=1,
            Material=new StandardMaterial3D { AlbedoColor=new Color("cdd2d7"), Metallic=.4f,
                CullMode=BaseMaterial3D.CullModeEnum.Disabled } } };
        AddChild(signalPole);
        // Repeat the active indication on the reverse for TV views from
        // beyond the marshal. Swap at the edge of the physical half-turn.
        static StandardMaterial3D Paint(string hex)=>new() {
            AlbedoColor=new Color(hex),ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded };
        static CylinderMesh Disc(float radius,float depth,string colour)=>new() {
            TopRadius=radius,BottomRadius=radius,Height=depth,
            RadialSegments=36,Rings=1,Material=Paint(colour) };
        paddle=new MeshInstance3D { Name="PitSignal",Mesh=Disc(.33f,.05f,"212831") };
        AddChild(paddle);
        stopFace=new MeshInstance3D { Name="Stop",Mesh=Disc(.308f,.062f,"e31e2f") };
        goFace=new MeshInstance3D { Name="Go",Mesh=Disc(.308f,.062f,"00995c"),Visible=false };
        paddle.AddChild(stopFace);
        paddle.AddChild(goFace);
        var bar=new BoxMesh { Size=new(.43f,.012f,.095f),Material=Paint("ffffff") };
        foreach(int face in new[]{-1,1})
        {
            stopFace.AddChild(new MeshInstance3D { Mesh=bar,Position=Vector3.Up*(face*.036f) });
            foreach(int side in new[]{-1,1})
                goFace.AddChild(new MeshInstance3D { Mesh=bar,Scale=new(.68f,1,1),
                    Position=new(side*.096f,face*.036f,0),Rotation=new(0,side*.71f,0) });
        }
    }

    // Local -Z faces the approaching driver. The service clock supplies a
    // linear phase after the crew steps clear. Finish the turn before lifting.
    internal void Signal(float go,int pitSide,float carry=0,float parked=0)
    {
        if(signalPole==null) MakeSignal();
        float turn=Mathf.SmoothStep(0,.44f,go);
        bool clear=turn>.5f && parked<.5f;
        if(goFace.Visible!=clear)
        {
            goFace.Visible=clear;
            stopFace.Visible=!clear;
        }
        float lift=Mathf.SmoothStep(.44f,1,go);
        float angle=Mathf.Lerp(.04f+1.09f*lift,Mathf.Pi/2,carry);
        // Tip the long pole forward before walking under the garage lintel.
        var tip=new Basis(Vector3.Right,-1.03f*carry*(1-parked));
        signalPole!.Basis=tip*new Basis(Vector3.Back,pitSide*(Mathf.Pi/2-angle));
        // Roll about the low shaft, then keep the chevron pointing up.
        // Turn back to STOP about the upright shaft at the garage.
        paddle.Basis=tip*new Basis(Vector3.Up,pitSide*Mathf.Pi*parked)*
            new Basis(Vector3.Back,-pitSide*.04f)*new Basis(Vector3.Right,Mathf.Pi*(.5f-turn));
        var axis=signalPole.Basis.Y;
        var grip=new Vector3(-pitSide*.15f*lift,Stature*(.73f+.07f*lift-.12f*carry),-.36f);
        // Slide the shaft through the palms as it comes upright. Set the
        // butt on the floor before the disc reaches the garage ceiling.
        float slide=parked>0?(grip.Y/axis.Y-.36f)*parked*(2-parked):0;
        signalPole.Position=grip+axis*(1.14f-slide);
        paddle.Position=grip+axis*(2.64f-slide);
        var hand=axis*(pitSide*.153f);
        var local=rigSpace.AffineInverse();
        Hold(local*(grip+hand),local*(grip-hand),1);
    }
}
