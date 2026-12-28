using System;
using Godot;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    Node3D? _convention;
    MultiMeshInstance3D? _eucalyptus;
    MultiMesh? _grove;
    StandardMaterial3D? _sunsetGlass;
    bool _highveld;
    static readonly StringName CityRain=new("rain");

    void PrepareHighveld(bool enabled)
    {
        if(!_highveld && !enabled) return;
        if(_convention!=null) _convention.Visible=false;
        if(_eucalyptus!=null) _eucalyptus.Visible=false;
        if(_midrand!=null) _midrand.Visible=false;
        _highveld=enabled;
        _finish.SetShaderParameter("highveld",enabled);
    }

    void HighveldLighting()
    {
        if(_sunsetGlass!=null) _sunsetGlass.EmissionEnergyMultiplier=Darkness*.72f;
        if(_midrandPaint is {} city)
        {
            city.SetShaderParameter(DarknessParam,Darkness);
            city.SetShaderParameter(CityRain,_rain);
        }
    }

    // Keep the flag on the paved shoulder. Follow the actual camber and taper
    // to the painted edge on the inside, never covering the gravel trap.
    void KyalamiApron(Sample a,Sample b,int i,int j,int side,float half)
    {
        const float inner=2.25f;
        float Width(int k)=>Math.Max(half+4.4f,_clearance.Gravel(k,side).start)-half-inner;
        float wa=Width(i),wb=Width(j);
        float Offset(float width,float t)=>side*(half+inner+width*t);
        // The narrow inside kerbs carry just the tricolour. On wider aprons
        // the green forks around a gold-edged black chevron.
        float Fork(Sample s,float width)=>Mathf.Clamp((width-2.25f)/1.8f,0,1)
            *Math.Max(0,1-Math.Abs(MathF.IEEERemainder(s.Distance,82))/10);
        float u=Fork(a,wa),v=Fork(b,wb);
        float left=0,right=0;
        void Band(float edge,float flare,uint colour)
        {
            float nextA=edge+u*flare,nextB=edge+v*flare;
            Strip(a,b,Offset(wa,left),Offset(wb,right),Offset(wa,nextA),Offset(wb,nextB),-.035f,colour,1);
            left=nextA; right=nextB;
        }
        Band(.28f,-.28f,0xcd2731);
        Band(.315f,-.28f,0xfffcf4);
        if(u>0 || v>0)
        {
            Band(.5f,-.31f,0x00875c);
            Band(.5f,-.24f,0xffb81c);
            Band(.5f,.24f,0x101010);
            Band(.5f,.31f,0xffb81c);
        }
        Band(.685f,.28f,0x00875c);
        Band(.72f,.28f,0xfffcf4);
        Band(1,0,0x123989);
    }

    bool KyalamiPits(V garage,V f,V r,float length)
    {
        const string file="res://Assets/Kyalami/Convention.glb";
        // Keep the service doorway wide enough for a full crew on edited pit straights.
        if(length<180 || !ResourceLoader.Exists(file)) return false;
        if(_convention==null)
        {
            Imports.Convention??=GD.Load<PackedScene>(file);
            _convention=Imports.Convention.Instantiate<Node3D>();
            AddChild(_convention);
            foreach(var node in _convention.FindChildren("*","MeshInstance3D",true,false))
            {
                var part=(MeshInstance3D)node;
                for(int i=0;i<part.Mesh.GetSurfaceCount();i++)
                {
                    if(part.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D glass ||
                        glass.ResourceName!="SunsetGlass") continue;
                    _sunsetGlass??=(StandardMaterial3D)glass.Duplicate();
                    _sunsetGlass.EmissionEnabled=true;
                    _sunsetGlass.Emission=new Color("ffc787");
                    part.SetSurfaceOverrideMaterial(i,_sunsetGlass);
                }
            }
        }
        var front=-r;
        var basis=new Basis(At(-Right(front),0),Vector3.Up,At(front,0));
        _convention.Transform=new Transform3D(basis.ScaledLocal(new(length/228,1,18f/22)),_batch.Aligned(garage,-.19f));
        _convention.Visible=true;
        var clock=garage-f*(length*.5f-11);
        TimingTower(clock,f,r);
        for(int i=-2;i<=2;i++)
        {
            var pole=garage+f*(length*.145f*i)-r*6;
            Box(pole,f,.17f,.17f,9,20,0xb5b7b7);
            VenueFlag(pole,19.9f,4.4f,CircuitFlag.SouthAfrica);
        }
        SetFlyoverSite("Kyalami Convention Centre",garage,15);
        return true;
    }

    void DrawHighveld(Layout layout,bool editing)
    {
        if(layout.Road.Length<2) return;
        _midrand??=MidrandHorizon();
        _midrand.Visible=true;
        UpdateDaylight();
        const string file="res://Assets/Kyalami/Eucalyptus.glb";
        if(editing || !ResourceLoader.Exists(file)) return;
        if(_eucalyptus==null)
        {
            Imports.Eucalyptus??=GD.Load<PackedScene>(file);
            var tree=Imports.Eucalyptus.Instantiate<Node3D>();
            var part=(MeshInstance3D)tree.FindChildren("*","MeshInstance3D",true,false)[0];
            _eucalyptus=new MultiMeshInstance3D { Name="HighveldGums", Multimesh=_grove=new MultiMesh {
                TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,Mesh=part.Mesh,InstanceCount=96 } };
            AddChild(_eucalyptus);
            tree.Free();
        }
        var trees=_grove!;
        int count=0;
        var random=new Random(4522);
        // Cover the full circuit, including the last sector, at both budgets.
        int spacing=Math.Max(1,layout.Road.Length/(ReducedTrackside?72:120));
        for(int i=0;i<layout.Road.Length && count<trees.InstanceCount;i+=spacing)
        {
            var s=layout.Road[i];
            // Sparse belts beyond the fencing. Leave the Leeukop exit clear
            // for the sightline across Mineshaft towards the city.
            if(s.Position.X< -450 || s.Segment==layout.PitSegment) continue;
            float side=random.Next(2)==0?1:-1;
            V p=s.Position+Right(s.Tangent)*side*random.Next(31,49);
            if(MainStands.Exists(stand=>V.DistanceSquared(p,stand)<34*34) ||
                !_clearance.Fits(p,s.Tangent,13,13) || !_clearance.BeyondRunoff(p,5) ||
                !ClearOfProps(p,s.Tangent,13,13)) continue;
            float scale=.72f+random.NextSingle()*.52f;
            var rotation=new Basis(Vector3.Up,random.NextSingle()*Mathf.Tau);
            trees.SetInstanceTransform(count++,new Transform3D(rotation.Scaled(new Vector3(scale,scale,scale)),
                At(p,HeightAt(p)-.68f)));
        }
        trees.VisibleInstanceCount=count;
        _eucalyptus.Visible=true;
    }
}
