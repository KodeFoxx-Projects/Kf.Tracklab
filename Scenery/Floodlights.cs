using Godot;
using System;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    Layout? _lightLayout;
    float _lightHalfWidth;
    MeshInstance3D? _towers;
    StandardMaterial3D? _towerPaint;
    Mesh? _towerShape;
    ImageTexture? _floodMap;
    bool _previewLamps=true;
    bool? _previewIndirect;

    internal void PreviewLights(bool shadows,bool? indirect,bool lamps)
    {
        Shadows(shadows);
        _previewIndirect=indirect;
        SetIndirectLighting((indirect ?? _detailedLight) && _perspective);
        if(lamps==_previewLamps) return;
        _previewLamps=lamps;
        UpdateFloodlights();
        _finish.SetShaderParameter("flood_map",lamps && _floodMap!=null?(Variant)_floodMap:default);
    }

    internal void PreviewSky(float rain,float sunshine)=>UpdateAtmosphere(rain,1-sunshine,sunshine);

    void ResetFloodlights(Layout? layout,float halfWidth)
    {
        _lightLayout=layout;
        _lightHalfWidth=halfWidth;
        if(_towers!=null)
        {
            _towers.Hide();
            _towers.Mesh=null;
            _towerShape?.Dispose();
            _towerShape=null;
        }
        if(_floodMap==null) return;
        _finish.SetShaderParameter("flood_map",default);
        _floodMap.Dispose();
        _floodMap=null;
    }

    void UpdateFloodlights()
    {
        // Build the masts and mask at launch for a moving session. Only the
        // light on the road fades in at dusk, with no mid-lap geometry work.
        if(!_previewLamps || !_perspective || (!_movingClock && Darkness<.5f) ||
            _lightLayout is not {Length:>0} layout)
        {
            _towers?.Hide();
            return;
        }
        if(_towers==null)
        {
            _towers=new MeshInstance3D { Name="Floodlights",
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride=_towerPaint=new StandardMaterial3D {
                    ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                    CullMode=BaseMaterial3D.CullModeEnum.Disabled,
                    VertexColorUseAsAlbedo=true,VertexColorIsSrgb=true } };
            AddChild(_towers);
        }
        if(_floodMap==null) BuildFloodlights(layout);
        FadeFloodlights();
        _towers.Show();
    }

    void FadeFloodlights()
    {
        if(_towerPaint!=null)
            _towerPaint.AlbedoColor=new Color(.58f,.64f,.69f).Lerp(Colors.White,Mathf.SmoothStep(.32f,.5f,Darkness));
    }

    // Bake overlapping beams into one metre-scale mask on first use. Follow
    // both centrelines so even tight hairpins and pit ramps stay illuminated.
    // The white lines, kerbs, walls and tarmac share one world-space lookup.
    void BuildFloodlights(Layout layout)
    {
        var mesh=new Batch();
        var road=layout.Road;
        V min=road[0].Position,max=min;
        void Include(Sample[] samples)
        {
            foreach(var s in samples)
            {
                min=V.Min(min,s.Position);
                max=V.Max(max,s.Position);
            }
        }
        Include(road);
        Include(layout.Pit);
        min-=new V(_lightHalfWidth+16);
        max+=new V(_lightHalfWidth+16);
        V span=max-min;
        float pitch=Math.Max(1.5f,Math.Max(span.X,span.Y)/1536);
        int width=(int)MathF.Ceiling(span.X/pitch),height=(int)MathF.Ceiling(span.Y/pitch);
        var levels=new byte[width*height];

        void Beams(Sample[] path,float radius,float spacing)
        {
            int steps=Math.Max(1,(int)MathF.Ceiling(path[^1].Distance/3));
            float reach=radius/pitch;
            for(int i=0;i<=steps;i++)
            {
                float distance=path[^1].Distance*i/steps;
                V centre=(SampleAt(path,distance).Position-min)/pitch-new V(.5f);
                float level=184-71*MathF.Cos(Mathf.Tau*distance/spacing);
                int right=Math.Min(width-1,(int)(centre.X+reach));
                int bottom=Math.Min(height-1,(int)(centre.Y+reach));
                for(int y=Math.Max(0,(int)(centre.Y-reach));y<=bottom;y++)
                for(int x=Math.Max(0,(int)(centre.X-reach));x<=right;x++)
                {
                    float t=Math.Max(0,1-V.DistanceSquared(new V(x,y),centre)/(reach*reach));
                    int index=y*width+x;
                    levels[index]=Math.Max(levels[index],(byte)(level*t*t*(3-2*t)));
                }
            }
        }

        int count=(int)MathF.Ceiling(layout.Length/46);
        float spacing=layout.Length/count;
        Beams(road,_lightHalfWidth+10,spacing);
        int index=0;
        for(int i=0;i<count;i++)
        {
            float target=(i+.5f)*spacing;
            while(index+1<road.Length && road[index].Distance<target) index++;
            // Try the other side or move along the shoulder when neighbouring
            // roads, a tighter barrier profile or a placed object block a site.
            ReadOnlySpan<int> shifts=[0,-4,4,-8,8];
            foreach(int shift in shifts)
            {
                int j=Math.Clamp(index+shift,0,road.Length-1);
                int side=i%2==0?1:-1;
                if(Tower(j,side) || Tower(j,-side)) break;
            }
        }

        bool Tower(int j,int side)
        {
            var s=road[j];
            float offset=Math.Max(_clearance.Edge(j,side).Offset,_clearance.Gravel(j,side).stop)+3;
            V outwards=Right(s.Tangent)*side;
            V p=s.Position+offset*outwards;
            foreach(var stand in MainStands)
                if(V.DistanceSquared(stand,p)<27*27) return false;
            if(!_clearance.Fits(p,s.Tangent,6,6) || !ClearOfProps(p,s.Tangent,5,5) ||
                !_clearance.BeyondRunoff(p,.75f)) return false;
            if(layout.Pit.Length>1 &&
                V.DistanceSquared(SampleAt(layout.Pit,layout.Pit[^1].Distance*.5f).Position,p)<18*18) return false;
            float ground=HeightAt(p)-.65f;
            Mast(mesh,p,-outwards,ground,Math.Max(ground,s.Height)+16);
            return true;
        }

        if(layout.Pit.Length>1 && layout.Pit[^1].Distance>0)
        {
            float length=layout.Pit[^1].Distance;
            Beams(layout.Pit,14,length/MathF.Ceiling(length/32));
            // The protected side of the pit divider is outside both lanes.
            foreach(var wall in _clearance.PitWalls)
            {
                if(wall.Material!=BarrierMaterial.Concrete) continue;
                float run=V.Distance(wall.A,wall.B);
                int lamps=(int)MathF.Ceiling(run/32);
                for(int i=0;i<lamps;i++)
                {
                    float t=(i+.5f)/lamps;
                    V p=V.Lerp(wall.A,wall.B,t);
                    var sample=SampleAt(layout.Pit,length*.5f+run*(t-.5f));
                    V inward=Right(sample.Tangent)*layout.PitSide;
                    if(!ClearOfProps(p,sample.Tangent,3,2)) continue;
                    Mast(mesh,p,inward,sample.Height+1.25f,sample.Height+12);
                }
            }
        }
        using var image=Image.CreateFromData(width,height,false,Image.Format.R8,levels);
        _floodMap=ImageTexture.CreateFromImage(image);
        _finish.SetShaderParameter("flood_map",_floodMap);
        _finish.SetShaderParameter("flood_bounds",new Vector4(min.X,min.Y,1/(width*pitch),1/(height*pitch)));
        _towers!.Mesh=_towerShape=mesh.Flush();
    }

    static void Mast(Batch mesh,V p,V aim,float ground,float top)
    {
        V along=Right(aim);
        Vector3 Corner(float x,float z,float y)=>At(p+along*x+aim*z,y);
        for(int i=-1;i<=1;i+=2)
        {
            mesh.Quad(Corner(-.19f,i*.19f,ground),Corner(.19f,i*.19f,ground),
                Corner(.12f,i*.12f,top),Corner(-.12f,i*.12f,top),0x6e7c89);
            mesh.Quad(Corner(i*.19f,-.19f,ground),Corner(i*.19f,.19f,ground),
                Corner(i*.12f,.12f,top),Corner(i*.12f,-.12f,top),0x394554);
        }
        // Tilt and splay the two LED banks to face both approaches.
        for(int side=-1;side<=1;side+=2)
        {
            Vector3 Face(float x,float y,float inset)=>
                Corner(side*x,.48f-.36f*x+.69f*y+inset,top+y);
            mesh.Quad(Face(0,-.8f,0),Face(2.16f,-.8f,0),Face(2.16f,.8f,0),Face(0,.8f,0),0x253346);
            for(int row=0;row<2;row++)
            for(int col=0;col<3;col++)
            {
                float x=.08f+col*.69f,y=-.71f+row*.76f;
                mesh.Quad(Face(x,y,.04f),Face(x+.61f,y,.04f),
                    Face(x+.61f,y+.66f,.04f),Face(x,y+.66f,.04f),0xf5fbff);
            }
        }
    }
}
