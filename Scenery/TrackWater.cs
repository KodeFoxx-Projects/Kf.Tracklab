using Godot;

namespace TrackLab;

public partial class CircuitWorld
{
    // One byte per physics cell. Reuse the image and texture through a
    // shower, the subsequent dry line and repeat stints at this circuit.
    byte[] _waterPixels=[];
    Image? _waterImage;
    ImageTexture? _waterTexture;
    Vector4 _waterCoords;
    float _roadLength, _overcast;
    float? _sunshine;
    readonly StringName _waterParams=new("water_coords");
    readonly StringName _rainParam=new("wetness");
    readonly StringName _cloudParam=new("overcast");
    readonly StringName _sunParam=new("sunshine");
    MultiMeshInstance3D? _canopyLight;

    // Reuse the live car's two front and two rear lamp banks. One road
    // material handles them, including when cinematic flares are off.
    readonly Vector4[] _roadLights=new Vector4[4];
    readonly StringName[] _lightKeys=[new("wet_lamp_a"),new("wet_lamp_b"),new("wet_lamp_c"),new("wet_lamp_d")];
    readonly StringName _lightAxis=new("wet_lamp_back");
    System.Action<Vector3,Vector3,Color,float,float>? _collectRoadLight;
    int _lightCount;
    Vector2 _back;
    void CollectRoadLight(Vector3 point,Vector3 axis,Color color,float power,float radius)
    {
        if(_lightCount==_roadLights.Length) return;
        var source=new Vector4(point.X,point.Y,point.Z,color.R>color.B?-power:power);
        if(_roadLights[_lightCount]!=source)
        {
            _roadLights[_lightCount]=source;
            _finish.SetShaderParameter(_lightKeys[_lightCount],source);
        }
        _lightCount++;
    }

    internal int RoadLights(RaceCar? car)
    {
        int previous=_lightCount;
        _lightCount=0;
        if(car!=null)
        {
            car.CollectLensLights(_collectRoadLight??=CollectRoadLight);
            var axis=car.GlobalBasis.Z;
            var back=new Vector2(axis.X,axis.Z).Normalized();
            if(_lightCount>0 && back!=_back)
            {
                _back=back;
                _finish.SetShaderParameter(_lightAxis,back);
            }
        }
        for(int i=_lightCount;i<previous;i++)
        {
            _roadLights[i]=Vector4.Zero;
            _finish.SetShaderParameter(_lightKeys[i],Vector4.Zero);
        }
        return _lightCount;
    }

    // Called at the weather sampling rate, independently of render FPS.
    public void UpdateTrackWater(HotLap race,bool variable=false)
    {
        if(variable)
        {
            // A dry sky can still be overcast. Sunshine and rainfall arrive
            // independently, with direct light diffused by falling rain.
            float sun=race.Sunlight*(1-race.Rainfall);
            UpdateAtmosphere(race.Rainfall,1-sun,sun);
        }
        float bulk=race.TrackWetness;
        if(bulk<=0 || _roadLength<=0)
        {
            DisableWaterMap();
            return;
        }
        int cols=race.WaterColumns, rows=race.WaterRows;
        if(_waterPixels.Length!=cols*rows) _waterPixels=new byte[cols*rows];
        race.CopyWater(_waterPixels);
        bool resize=_waterImage==null || _waterImage.GetWidth()!=cols || _waterImage.GetHeight()!=rows;
        _waterImage??=new Image();
        _waterImage.SetData(cols,rows,false,Image.Format.R8,_waterPixels);
        if(_waterTexture==null)
        {
            _waterTexture=ImageTexture.CreateFromImage(_waterImage);
            _finish.SetShaderParameter("water_grid",_waterTexture);
        }
        else if(resize) _waterTexture.SetImage(_waterImage);
        else _waterTexture.Update(_waterImage);

        // Column zero is road distance zero, not the timing line. Sample
        // cell centres, wrapping only along the lap and including both edges.
        var coords=new Vector4(1/_roadLength,.5f/cols,.5f-.5f/rows,bulk);
        if(_waterCoords==coords) return;
        _waterCoords=coords;
        _finish.SetShaderParameter(_waterParams,coords);
    }

    public void ClearTrackWater()
    {
        DisableWaterMap();
        RoadLights(null);
        UpdateAtmosphere(0,0);
    }

    void DisableWaterMap()
    {
        if(_waterCoords==Vector4.Zero) return;
        _waterCoords=Vector4.Zero;
        _finish.SetShaderParameter(_waterParams,_waterCoords);
    }

    void UpdateAtmosphere(float rain,float cloud,float? sunshine=null)
    {
        if(_rain==rain && _overcast==cloud && _sunshine==sunshine) return;
        _rain=rain;
        _overcast=cloud;
        SeatWeather();
        _sunshine=sunshine;
        _finish.SetShaderParameter(_rainParam,rain);
        _finish.SetShaderParameter(_cloudParam,cloud);
        if(_air.Sky.SkyMaterial is ShaderMaterial sky)
        {
            sky.SetShaderParameter(_cloudParam,cloud);
            sky.SetShaderParameter(_sunParam,sunshine??0);
        }
        _air.FogLightColor=new Color("abc2d3").Lerp(new Color("94a4b4"),rain)
            .Lerp(new Color("eadac3"),.34f*(sunshine??0));
        _air.FogDensity=.94f+.06f*rain;
        _canopyLight??=GetNode<MultiMeshInstance3D>("CanopyLight");
        _canopyLight.Visible=cloud<.2f;
        UpdateDaylight();
    }
}
