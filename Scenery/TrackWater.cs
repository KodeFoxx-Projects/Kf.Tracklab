using Godot;
using System;
using V=System.Numerics.Vector2;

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
    Sample[] _wearRoad=[];
    Sample[]? _wearBoundsRoad;
    V _wearLo,_wearHi;
    Image? _rubberImage,_vergeImage;
    ImageTexture? _rubberMap,_vergeMap;
    byte[] _rubberPixels=[],_grassPixels=[],_grassPrevPixels=[],_vergePixels=[];
    int _rubberRevision=-1,_grassRevision,_vergeWidth,_vergeHeight;
    readonly StringName _rubberCoords=new("rubber_coords");
    readonly StringName _vergeCoords=new("verge_coords");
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
        if(race.RubberActive && _roadLength>0) UpdateDeposits(race);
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
        _rubberRevision=-1;
        _grassRevision=0;
        _vergeWidth=_vergeHeight=0;
        Array.Clear(_grassPrevPixels);
        _finish.SetShaderParameter(_rubberCoords,Vector3.Zero);
        _finish.SetShaderParameter(_vergeCoords,Vector4.Zero);
        _lawnPaint.SetShaderParameter(_vergeCoords,Vector4.Zero);
        DisableWaterMap();
        RoadLights(null);
        UpdateAtmosphere(0,0);
    }

    void UpdateDeposits(HotLap race)
    {
        int cols=race.WaterColumns, rows=race.WaterRows;
        int rubberRev=race.RubberRevision;
        if(_rubberRevision!=rubberRev || _rubberPixels.Length!=cols*rows)
        {
            _rubberRevision=rubberRev;
            if(_rubberPixels.Length!=cols*rows) _rubberPixels=new byte[cols*rows];
            race.CopyRubber(_rubberPixels);
            UploadWear(ref _rubberImage,ref _rubberMap,"rubber_grid",cols,rows,_rubberPixels);
            _finish.SetShaderParameter(_rubberCoords,new Vector3(1/_roadLength,.5f/cols,.5f-.5f/rows));
        }

        if(_grassRevision==race.GrassWearRevision || _wearRoad.Length<2) return;
        _grassRevision=race.GrassWearRevision;
        if(_grassRevision==0)
        {
            _vergeWidth=_vergeHeight=0;
            Array.Clear(_grassPrevPixels);
            _finish.SetShaderParameter(_vergeCoords,Vector4.Zero);
            _lawnPaint.SetShaderParameter(_vergeCoords,Vector4.Zero);
            return;
        }
        // The grass can be one flat quad spanning the entire venue. Project
        // only changed off-road passes into a bounded world-space mask.
        rows=race.GrassRows;
        int cellCount=cols*rows;
        if(_grassPixels.Length!=cellCount) _grassPixels=new byte[cellCount];
        bool hadPrev=_grassPrevPixels.Length==cellCount;
        if(!hadPrev) _grassPrevPixels=new byte[cellCount];
        race.CopyGrassWear(_grassPixels);
        if(!ReferenceEquals(_wearBoundsRoad,_wearRoad))
        {
            V bLo=_wearRoad[0].Position,bHi=bLo;
            foreach(var s in _wearRoad) { bLo=V.Min(bLo,s.Position); bHi=V.Max(bHi,s.Position); }
            _wearLo=bLo;
            _wearHi=bHi;
            _wearBoundsRoad=_wearRoad;
        }
        float margin=race.GrassHalfWidth+5;
        V lo=_wearLo-new V(margin);
        V size=_wearHi+new V(margin)-lo;
        // Half-metre texels resolve the gap between left and right wheels.
        // Keep the cap on large venues and only upload after contact changes.
        int width=Math.Clamp((int)(2*size.X),32,1536), height=Math.Clamp((int)(2*size.Y),32,1536);
        bool fullRebuild=!hadPrev || _vergeWidth!=width || _vergeHeight!=height || _vergePixels.Length!=width*height;
        if(!fullRebuild)
        {
            for(int i=0;i<cellCount;i++)
                if(_grassPixels[i]<_grassPrevPixels[i]) { fullRebuild=true; break; }
        }
        if(fullRebuild)
        {
            if(_vergePixels.Length!=width*height) _vergePixels=new byte[width*height];
            else Array.Clear(_vergePixels);
            _vergeWidth=width;
            _vergeHeight=height;
        }
        var scale=new V(width,height)/size;
        for(int x=0;x<cols;x++)
        {
            bool colDirty=false;
            if(!fullRebuild)
            {
                for(int y=0;y<rows;y++)
                {
                    int idx=y*cols+x;
                    if(_grassPixels[idx]!=_grassPrevPixels[idx]) { colDirty=true; break; }
                }
                if(!colDirty) continue;
            }
            float distance=x*_roadLength/cols;
            int i=SurfaceMap.Interval(_wearRoad,distance);
            var s=_wearRoad[i];
            var centre=s.Position+s.Tangent*(distance-s.Distance)-lo;
            var right=SurfaceMap.Right(s.Tangent);
            for(int y=0;y<rows;y++)
            {
                int idx=y*cols+x;
                byte wear=_grassPixels[idx];
                if(wear==0 || (!fullRebuild && wear==_grassPrevPixels[idx])) continue;
                var p=centre+right*((2f*y/(rows-1)-1)*race.GrassHalfWidth);
                // Fill the five-metre bin along the road, including diagonals.
                for(int d=-6;d<=6;d++)
                {
                    var target=(p+s.Tangent*(d*.4f))*scale;
                    int u=(int)target.X,v=(int)target.Y;
                    if((uint)u>=width || (uint)v>=height) continue;
                    int k=v*width+u;
                    _vergePixels[k]=Math.Max(_vergePixels[k],wear);
                }
            }
        }
        Buffer.BlockCopy(_grassPixels,0,_grassPrevPixels,0,cellCount);
        UploadWear(ref _vergeImage,ref _vergeMap,"verge_grid",width,height,_vergePixels);
        var vergeCoords=new Vector4(lo.X,lo.Y,1/size.X,1/size.Y);
        _finish.SetShaderParameter(_vergeCoords,vergeCoords);
        _lawnPaint.SetShaderParameter(_vergeCoords,vergeCoords);
    }

    void UploadWear(ref Image? image,ref ImageTexture? texture,string name,int width,int height,byte[] pixels)
    {
        bool resize=image==null || image.GetWidth()!=width || image.GetHeight()!=height;
        image??=new Image();
        image.SetData(width,height,false,Image.Format.R8,pixels);
        if(texture==null)
        {
            texture=ImageTexture.CreateFromImage(image);
            _finish.SetShaderParameter(name,texture);
            if(name=="verge_grid") _lawnPaint.SetShaderParameter(name,texture);
        }
        else if(resize) texture.SetImage(image);
        else texture.Update(image);
    }

    void DisableWaterMap()
    {
        if(_waterCoords==Vector4.Zero) return;
        _waterCoords=Vector4.Zero;
        _finish.SetShaderParameter(_waterParams,_waterCoords);
    }

    // The light rig samples the air at 8 Hz. Record what the camera saw,
    // separately from the rain streaks and the water remaining on the road.
    internal readonly record struct SkyState(float Rain,float? Sun,float Hour,bool Moving);
    internal SkyState CurrentSky=>new(_rain,_sunshine,_hour,_movingClock);

    internal void ApplySky(SkyState sky)
    {
        SetClockHour(sky.Hour,sky.Moving);
        if(sky.Sun is float sun) UpdateAtmosphere(sky.Rain,1-sun,sun);
        else WetSurface(sky.Rain);
    }

    internal void ReplayWater(float bulk)
    {
        // Clips store bulk water only. Never sample the live lap's tyre grooves.
        var coords=new Vector4(-1,0,0,bulk);
        if(_waterCoords==coords) return;
        _waterCoords=coords;
        _finish.SetShaderParameter(_waterParams,coords);
    }

    void UpdateAtmosphere(float rain,float cloud,float? sunshine=null)
    {
        if(_rain==rain && _overcast==cloud && _sunshine==sunshine) return;
        _rain=rain;
        _overcast=cloud;
        SeatWeather();
        _sunshine=sunshine;
        _finish.SetShaderParameter(_rainParam,rain);
        _lawnPaint.SetShaderParameter(_rainParam,rain);
        _woodlandPaint.SetShaderParameter(_rainParam,rain);
        _finish.SetShaderParameter(_cloudParam,cloud);
        _lawnPaint.SetShaderParameter(_cloudParam,cloud);
        if(_skyMaterial is {} sky)
        {
            sky.SetShaderParameter(_cloudParam,cloud);
            sky.SetShaderParameter(_sunParam,sunshine??0);
        }
        _air.FogDensity=.94f+.06f*rain;
        UpdateDaylight();
    }
}
