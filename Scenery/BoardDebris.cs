using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Trackside
{
    const int ChipsPerBoard=12;
    MultiMesh _foam=null!;
    Sample[] _boardRoad=[];
    float _boardHalf;
    public float DebrisDistance { get; private set; }
    public bool DebrisOnRoad { get; private set; }
    internal int FoamPieces=>_foam.VisibleInstanceCount;

    // Board chips are non-colliding. Marshals collect the loose foam
    // without replacing missing markers until the next session.
    public void ClearBoardDebris()
    {
        DebrisOnRoad=false;
        if(_foam==null) return;
        _foam.VisibleInstanceCount=0;
        for(int i=0;i<Boards.Length;i++)
        {
            ref var impact=ref _impacts[i];
            if(!impact.Broken || impact.Cleared) continue;
            if(impact.Time<1.6f) --_moving;
            impact.Cleared=true;
            int panel=2*(Boards[i].Metres/100);
            for(int part=0;part<2;part++)
                _panels[panel+part].SetInstanceTransform(_panelSlots[i],default);
        }
    }

    float FoamGround(V p,float distance,float radius,ref Impact hit)
    {
        int hint=SurfaceMap.Interval(_boardRoad,distance);
        var road=SurfaceMap.Project(_boardRoad,p,hint);
        float margin=Math.Abs(road.Offset)-_boardHalf;
        hit.OnRoad|=margin<radius;
        var s=_boardRoad[road.Index];
        bool kerb=road.Offset<0?s.LeftKerb:s.RightKerb;
        float surface=margin<=radius?.055f:
            kerb && margin<2.25f+radius?.10f:
            margin<(kerb?4.4f:1.5f)+radius?-.025f:-.47f;
        return terrain.HeightAt(p)+surface;
    }

    void SprayFoam(DistanceBoard b,ref Impact hit)
    {
        // Air drag quickly scrubs away forward speed. A fast glancing
        // strike can blow chips back over the edge line, a nudge cannot.
        V right=SurfaceMap.Right(b.Forward);
        for(int i=0;i<ChipsPerBoard;i++)
        {
            float phase=(b.Distance*.017f+i*2.4f);
            var (sin,cos)=MathF.SinCos(phase);
            float spread=.65f+hit.Energy*5.25f;
            float flight=.44f+.52f*hit.Energy+.14f*cos;
            float t=Math.Min(hit.Time,flight);
            float u=t/flight;
            float slide=Math.Clamp((hit.Time-flight)/.47f,0,1);
            float bounce=MathF.Sin(slide*MathF.PI)*(1-slide);
            float advance=u*(1.55f-.55f*u)+.18f*slide;
            float scale=.49f+.8f*(i%4)/3;
            V travel=hit.Travel*(.6f+hit.Energy*(5.2f+3.1f*cos))+right*(sin*spread);
            V p=b.Position+right*(sin*.44f)+travel*advance;
            float h=FoamGround(p,b.Distance,.12f*scale,ref hit)+.071f*scale+
                (1.3f+.27f*sin)*(1-u)+4.905f*t*(flight-t)+.37f*bounce;
            var spin=new Basis(Vector3.Up,phase+hit.Direction*(u+.3f*slide)*3.7f)*
                new Basis(Vector3.Right,(u+.06f*bounce)*Mathf.Tau*(1+i%3));
            _foam.SetInstanceTransform(hit.FirstChip+i,new Transform3D(spin.Scaled(Vector3.One*scale),Point(p,h)));
        }
    }
}
