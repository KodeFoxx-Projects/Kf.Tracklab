using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum TrackTime { Day, Morning, Sunset, Night }

// Water, rubber and grass wear share the same wrapped station and row order.
internal readonly struct TrackGrid
{
    readonly float _length;
    internal readonly float HalfWidth, PerMetre;
    internal readonly int Columns, Rows;

    internal TrackGrid(float length,float halfWidth)
    {
        _length=length;
        HalfWidth=halfWidth;
        Columns=WetTrack.Columns(length);
        Rows=WetTrack.Rows(halfWidth);
        PerMetre=Columns/length;
    }

    internal (int,int,float,float) Cells(float distance,float offset)
    {
        float x=distance%_length;
        if(x<0) x+=_length;
        x*=PerMetre;
        float y=Math.Clamp(.5f+.5f*offset/HalfWidth,0,1)*(Rows-1);
        int i=Math.Min((int)x,Columns-1), j=Math.Min((int)y,Rows-2);
        return (j*Columns+i,j*Columns+(i+1==Columns?0:i+1),x-i,y-j);
    }
}

// Road station zero is the first mesh sample, independent of the timing line.
// The rain reservoir and refill clock are global. Only tyre contact changes
// cells, so a physics step costs the same on a short oval and a long circuit.
internal sealed class WetTrack
{
    readonly TrackGrid _grid;
    readonly Layout? _variableWidth;
    readonly float[] _drainage, _tracks;
    double _level, _refill;
    public float Level => (float)_level;

    public WetTrack(Circuit circuit, Layout layout, float level)
    {
        _level=level;
        _grid=new(layout.Length,circuit.Width*.5f);
        if(circuit.Points.Exists(p=>p.Width.HasValue)) _variableWidth=layout;
        _drainage=new float[_grid.Columns*_grid.Rows];
        _tracks=new float[_drainage.Length];
        for(int i=0;i<_grid.Columns;i++)
        {
            float d=i/_grid.PerMetre;
            var sample=layout.Road[SurfaceMap.Interval(layout.Road,d)];
            // Low points collect water. Positive banking drains to the right.
            float hollow=Math.Clamp(Geometry.HeightAt(layout,d-25)+Geometry.HeightAt(layout,d+25)
                -2*Geometry.HeightAt(layout,d),-1,1);
            // Model drainage by the cross-slope component of gravity. Keep
            // steep banks distinct instead of flattening everything past 6°.
            float slope=MathF.Sin(Geometry.BankingAt(layout,d)*(MathF.PI/180));
            float bank=slope/MathF.Sqrt(.012f+slope*slope);
            float half=_variableWidth==null?_grid.HalfWidth:Geometry.WidthAt(layout,d)*.5f;
            if(_variableWidth!=null) sample=sample with { Width=2*half };
            float phase=MathF.Tau*i/_grid.Columns;
            float patch=phase*Math.Max(1,MathF.Round(layout.Length/87));
            float ripple=phase*Math.Max(1,MathF.Round(layout.Length/43));
            for(int j=0;j<_grid.Rows;j++)
            {
                float side=2f*j/(_grid.Rows-1)-1;
                float camber=.055f*bank*side+.04f*hollow;
                // Small undulations below the resolution of the centreline.
                // Integer cycles close both patterns across the mesh seam.
                float texture=.058f*MathF.Sin(patch+side*2)+.04f*MathF.Sin(ripple-side*5);
                // Modest design adjustments to retained water. Bilinear
                // sampling blends the same film for grip, AI and rendering.
                float retention=RoadPaving.At(circuit,sample,d,side*half) switch
                {
                    RoadFinish.Fresh=>-.04f,
                    RoadFinish.Concrete=>.02f,
                    RoadFinish.Patched=>.03f,
                    RoadFinish.Worn=>.05f,
                    _=>0
                };
                _drainage[j*_grid.Columns+i]=1+Math.Clamp(camber+texture+retention,-.14f,.14f);
            }
        }
    }

    public static int Columns(float length) => Math.Clamp((int)MathF.Ceiling(length/5),2,8192);
    public static int Rows(float halfWidth) => 2*(int)MathF.Ceiling(halfWidth*2)+1;

    public void Advance(float dt, float rain, float sunlight)
    {
        // A cloudburst wets the road faster than it drains. Full sun clears
        // a soaked track in about two minutes, overcast skies in six.
        if(_level<rain) _level=Math.Min(rain,_level+dt*(.012+.007*rain));
        else if(_level>rain)
        {
            _level=Math.Max(rain,_level-dt*(.0028+.0055*sunlight));
            if(_level==0) { Array.Clear(_tracks); _refill=0; }
        }
        // Integrate rainfall once, even when the weather changes between
        // visits. A narrow cleared path fills back in over several minutes.
        _refill+=dt*rain*.0011;
    }

    float Depth(int index)
    {
        float displaced=Math.Max(0,_tracks[index]-(float)_refill);
        return Math.Max(0,Math.Min(1,Level*_drainage[index])-displaced);
    }

    public void Copy(Span<byte> pixels)
    {
        for(int i=0;i<_tracks.Length;i++) pixels[i]=(byte)(Depth(i)*255+.5f);
    }

    // Sample before sweeping. Distance weighting prevents a slow car or
    // locked stationary wheel from draining a whole patch by waiting there.
    public float Sample(float distance,float offset,float travel=0,bool untouched=false)
    {
        // The texture stretches edge to edge. Convert plan metres to that
        // same coordinate so the outside lane leaves a visible dry line.
        if(_variableWidth!=null) offset*=2*_grid.HalfWidth/Math.Max(1,Geometry.WidthAt(_variableWidth,distance));
        var (a,b,u,v)=_grid.Cells(distance,offset);
        float amount=Math.Abs(offset)<=_grid.HalfWidth ? .18f*travel*_grid.PerMetre : 0;
        float Corner(int k,float weight)
        {
            float depth=untouched?Math.Min(1,Level*_drainage[k]):Depth(k);
            // Tread moves standing water much more readily than the thin
            // film left in asphalt pores. A damp line never dries instantly.
            if(amount>0 && depth>0)
                _tracks[k]=Math.Max((float)_refill,_tracks[k])+depth*depth*amount*weight;
            return depth*weight;
        }
        return Corner(a,(1-u)*(1-v))+Corner(b,u*(1-v))+
            Corner(a+_grid.Columns,(1-u)*v)+Corner(b+_grid.Columns,u*v);
    }
}

public sealed partial class HotLap
{
    WetTrack? _water;
    public float Rainfall { get; private set; }
    public float Sunlight { get; private set; }
    public TrackTime TimeOfDay { get; private set; }
    public float TrackTempC { get; private set; }=34;
    // The forecast controls cloud cover. A clear night supplies no solar heat.
    float SolarHeat=>Sunlight*(TimeOfDay switch
    {
        TrackTime.Morning=>.36f, TrackTime.Sunset=>.16f, TrackTime.Night=>0, _=>1
    });

    // Relative game temperatures. Wet asphalt has a smaller day/night range.
    public static float StartingTemperature(TrackTime time,float water)
    {
        float cooling=time switch { TrackTime.Morning=>12,TrackTime.Sunset=>6,TrackTime.Night=>17,_=>0 };
        return 34-cooling-(16-.7f*cooling)*MathF.Sqrt(water);
    }

    public void StartClimate(TrackTime time)
    {
        TimeOfDay=time;
        TrackTempC=StartingTemperature(time,TrackWetness);
    }

    public void AdvanceTemperature(float dt)
    {
        float air=TimeOfDay switch { TrackTime.Morning=>18,TrackTime.Sunset=>21,TrackTime.Night=>16,_=>23 };
        float equilibrium=air+20*SolarHeat-5*TrackWetness;
        TrackTempC+=(equilibrium-TrackTempC)*(dt/55f);
    }
    /// <summary>Bulk water level before local drainage and traffic. Zero means completely dry.</summary>
    public float TrackWetness => _water?.Level ?? 0;
    /// <summary>Mean water under the two tyre paths at the last physics step.</summary>
    public float LocalWetness { get; private set; }

    /// <summary>Change the weather without resetting the surface, tyres or initial timing preset.</summary>
    public void SetRain(float rainfall,float sunlight=0)
    {
        if(!float.IsFinite(rainfall) || !float.IsFinite(sunlight)) return;
        Rainfall=Math.Clamp(rainfall,0,1);
        Sunlight=Math.Clamp(sunlight,0,1);
        if(Rainfall>0 && _water==null)
        {
            ClearKerbLines();
            _water=new WetTrack(_circuit,_layout,0);
        }
    }

    public int WaterColumns => WetTrack.Columns(_layout.Length);
    public int WaterRows => WetTrack.Rows(_halfWidth);
    /// <summary>Wrapped distance from road sample zero, signed right offset, both in metres.</summary>
    public float WaterAt(float distance,float offset) => _water?.Sample(distance,offset) ?? 0;

    internal float SceneStation=>_road.Distance;

    /// <summary>At the selected road station, metres right of centre. Water is
    /// saturation (0–1) and grip is the mounted tyre's dry-reference multiplier.</summary>
    internal (float Water,float Grip,float Cleared) SceneSurface(float lateral,float? station=null)
    {
        float distance=station??SceneStation;
        float water=WaterAt(distance,lateral);
        float undriven=_water?.Sample(distance,lateral,untouched:true) ?? 0;
        return (water,SurfaceGrip(water,RubberAt(distance,lateral))*ConditionGrip,undriven-water);
    }

    /// <summary>R8 rows from left edge to right edge. Column i is at i * length / columns.</summary>
    public void CopyWater(Span<byte> pixels)
    {
        pixels=pixels[..(WaterColumns*WaterRows)];
        if(_water==null) pixels.Clear();
        else _water.Copy(pixels);
    }

    void UpdateWaterContact(float dt)
    {
        LocalWetness=TrackWetness;
        float rubber=0;
        if((LocalWetness>0 || RubberActive) && _state==State.Running && Surface!=Surface.Pit && WithinTrackLimits)
        {
            // Match the two side contact patches in Vehicle.Integrate.
            float alignment=Math.Abs(V.Dot(Forward,_road.Forward));
            float side=.84f*_car.HalfWidth*alignment;
            float travel=Speed*dt*alignment;
            if(LocalWetness>0)
            {
                float left=_water!.Sample(_road.Distance,_road.Offset-side,travel);
                float right=_water.Sample(_road.Distance,_road.Offset+side,travel);
                LocalWetness=.5f*(left+right);
            }
            if(RubberActive)
                rubber=.5f*(RubberAt(_road.Distance,_road.Offset-side)+RubberAt(_road.Distance,_road.Offset+side));
        }
        _rubber=TyreSetup.Select(_class,Compound,LocalWetness);
        if(rubber>0) _rubber=_rubber with { Grip=_rubber.Grip*RubberFactor(LocalWetness,rubber) };
    }
}
