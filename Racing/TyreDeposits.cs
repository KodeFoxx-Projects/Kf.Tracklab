using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

// Each loaded wheel writes only its four neighbours. The rain integral
// removes rubber even from unvisited cells without a lap-wide physics scan.
internal sealed class TyreDeposits
{
    readonly TrackGrid _grid;
    readonly Layout? _variableWidth;
    readonly float[] _cells;
    double _wash;
    internal int ContactRevision { get; private set; }

    internal TyreDeposits(float length,float halfWidth,Layout? variableWidth=null)
    {
        _grid=new(length,halfWidth);
        _variableWidth=variableWidth;
        _cells=new float[_grid.Columns*_grid.Rows];
    }

    internal void Seed(Layout layout,RaceLine line)
    {
        // A busy session leaves a broad band around the dry reference line.
        // Interpolate offsets, not positions, to stay on the selected deck.
        var road=layout.Road;
        float Offset(int i)=>V.Dot(line.Positions[i]-road[i].Position,SurfaceMap.Right(road[i].Tangent));
        for(int i=0;i<_grid.Columns;i++)
        {
            float d=i/_grid.PerMetre;
            int k=SurfaceMap.Interval(road,d);
            float t=(d-road[k].Distance)/Math.Max(.0001f,road[k+1].Distance-road[k].Distance);
            float centre=float.Lerp(Offset(k),Offset(k+1),t);
            float half=_variableWidth==null?_grid.HalfWidth:Geometry.WidthAt(layout,d)*.5f;
            for(int j=0;j<_grid.Rows;j++)
            {
                float side=(2f*j/(_grid.Rows-1)-1)*half;
                float u=Math.Clamp((2.8f-Math.Abs(side-centre))*.5f,0,1);
                _cells[j*_grid.Columns+i]=.72f*u*u*(3-2*u);
            }
        }
        ++ContactRevision;
    }

    internal void Wash(float dt,float rain)
    {
        int before=(int)(_wash*255);
        _wash+=dt*rain*.001;
        if((int)(_wash*255)!=before) ++ContactRevision;
    }
    float Level(int i)=>Math.Clamp(_cells[i]-(float)_wash,0,1);
    static byte Pixel(float value)=>(byte)(value*255+.5f);

    internal float Sample(float distance,float offset,float deposit=0)
    {
        // Rubber and water share normalised road UVs. Grass uses world metres.
        if(_variableWidth!=null) offset*=2*_grid.HalfWidth/Math.Max(1,Geometry.WidthAt(_variableWidth,distance));
        if(Math.Abs(offset)>_grid.HalfWidth) return 0;
        var (a,b,u,v)=_grid.Cells(distance,offset);
        float amount=Math.Min(1,deposit*_grid.PerMetre);
        float Corner(int i,float weight)
        {
            float current=Level(i);
            if(amount>0)
            {
                _cells[i]=(float)_wash+current+(1-current)*amount*weight;
                if(Pixel(current)!=Pixel(Level(i))) ++ContactRevision;
            }
            return current*weight;
        }
        return Corner(a,(1-u)*(1-v))+Corner(b,u*(1-v))+
            Corner(a+_grid.Columns,(1-u)*v)+Corner(b+_grid.Columns,u*v);
    }

    internal void Copy(Span<byte> pixels)
    {
        for(int i=0;i<_cells.Length;i++) pixels[i]=Pixel(Level(i));
    }
}

public sealed partial class HotLap
{
    TyreDeposits? _deposits, _grassWear;
    public bool RubberActive=>_deposits!=null;
    public bool StartedRubberedIn { get; private set; }
    public float GrassHalfWidth=>_maxHalfWidth+12;
    public int GrassRows=>WetTrack.Rows(GrassHalfWidth);
    public int RubberRevision=>_deposits?.ContactRevision ?? 0;
    public int GrassWearRevision=>_grassWear?.ContactRevision ?? 0;

    /// <summary>Initialise once at Hotlap launch. Pit stops and weather changes retain the surface.</summary>
    public void StartRubber(bool rubberedIn)
    {
        StartedRubberedIn=rubberedIn;
        _deposits=new(_layout.Length,_halfWidth,_circuit.Points.Exists(p=>p.Width.HasValue)?_layout:null);
        _grassWear=new(_layout.Length,GrassHalfWidth);
        if(rubberedIn) _deposits.Seed(_layout,_line);
    }

    public float RubberAt(float distance,float signedOffset)=>_deposits?.Sample(distance,signedOffset) ?? 0;

    public void CopyRubber(Span<byte> pixels)
    {
        if(_deposits==null) pixels[..(WaterColumns*WaterRows)].Clear();
        else _deposits.Copy(pixels);
    }

    public void CopyGrassWear(Span<byte> pixels)
    {
        if(_grassWear==null) pixels[..(WaterColumns*GrassRows)].Clear();
        else _grassWear.Copy(pixels);
    }

    // Game tuning: a fully seasoned dry line gains 2%. A water film
    // progressively reverses that advantage, capped at a 3% loss.
    static float RubberFactor(float water,float rubber)=>1+rubber*(.02f-.05f*Math.Min(1,2.5f*water));
    float SurfaceGrip(float water,float rubber)=>TyreSetup.Select(_class,Compound,water).Grip*RubberFactor(water,rubber);

    /// <summary>Dry-reference grip for the mounted compound and its current condition.</summary>
    public float LineGripAt(float distance,float signedOffset)=>
        SurfaceGrip(WaterAt(distance,signedOffset),RubberAt(distance,signedOffset))*ConditionGrip;

    void LeaveDeposit(Contact road,WheelPatch patch,float dt)
    {
        if(_state!=State.Running || patch.Load<=0 || !patch.Rubber) return;
        float travel=patch.Velocity.Length()*dt;
        if(patch.Surface==Surface.Grass)
            _grassWear!.Sample(road.Distance,road.Offset,.65f*travel);
        else if(patch.Surface==Surface.Asphalt && patch.Water<.2f)
            _deposits!.Sample(road.Distance,road.Offset,travel*(.09f+.15f*patch.Scrub)*(1-5*patch.Water));
    }
}
