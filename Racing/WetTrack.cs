using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public enum TrackTime { Day, Morning, Sunset, Night }

// Road station zero is the first mesh sample, independent of the timing line.
// The rain reservoir and refill clock are global. Only tyre contact changes
// cells, so a physics step costs the same on a short oval and a long circuit.
internal sealed class WetTrack
{
    readonly int _columns, _rows;
    readonly float _halfWidth, _length, _perMetre;
    readonly float[] _drainage, _tracks;
    double _level, _refill;
    public float Level => (float)_level;

    public WetTrack(Layout layout, float halfWidth, float level)
    {
        _level=level;
        _halfWidth=halfWidth;
        _length=layout.Length;
        _columns=Columns(_length);
        _rows=Rows(halfWidth);
        _perMetre=_columns/_length;
        _drainage=new float[_columns*_rows];
        _tracks=new float[_drainage.Length];
        for(int i=0;i<_columns;i++)
        {
            float d=i/_perMetre;
            // Low points collect water. Positive banking drains to the right.
            float hollow=Math.Clamp(Geometry.HeightAt(layout,d-25)+Geometry.HeightAt(layout,d+25)
                -2*Geometry.HeightAt(layout,d),-1,1);
            float bank=Math.Clamp(Geometry.BankingAt(layout,d)/6,-1,1);
            float phase=MathF.Tau*i/_columns;
            float patch=phase*Math.Max(1,MathF.Round(_length/87));
            float ripple=phase*Math.Max(1,MathF.Round(_length/43));
            for(int j=0;j<_rows;j++)
            {
                float side=2f*j/(_rows-1)-1;
                float camber=.055f*bank*side+.04f*hollow;
                // Small undulations below the resolution of the centreline.
                // Integer cycles close both patterns across the mesh seam.
                float texture=.058f*MathF.Sin(patch+side*2)+.04f*MathF.Sin(ripple-side*5);
                _drainage[j*_columns+i]=1+Math.Clamp(camber+texture,-.14f,.14f);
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
        float x=distance%_length;
        if(x<0) x+=_length;
        x*=_perMetre;
        float y=Math.Clamp(.5f+.5f*offset/_halfWidth,0,1)*(_rows-1);
        int i=Math.Min((int)x,_columns-1), j=Math.Min((int)y,_rows-2);
        float u=x-i,v=y-j;
        int a=j*_columns+i, b=j*_columns+(i+1==_columns?0:i+1);
        float amount=Math.Abs(offset)<=_halfWidth ? .18f*travel*_perMetre : 0;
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
            Corner(a+_columns,(1-u)*v)+Corner(b+_columns,u*v);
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
            _water=new WetTrack(_layout,_halfWidth,0);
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
        return (water,TyreSetup.Select(_class,Compound,water).Grip*ConditionGrip,undriven-water);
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
        if(LocalWetness>0 && _state==State.Running && Surface!=Surface.Pit && WithinTrackLimits)
        {
            // Match the two side contact patches in Vehicle.Integrate.
            float alignment=Math.Abs(V.Dot(Forward,_road.Forward));
            float side=.84f*_car.HalfWidth*alignment;
            float travel=Speed*dt*alignment;
            float left=_water!.Sample(_road.Distance,_road.Offset-side,travel);
            float right=_water.Sample(_road.Distance,_road.Offset+side,travel);
            LocalWetness=.5f*(left+right);
        }
        _rubber=TyreSetup.Select(_class,Compound,LocalWetness);
    }
}
