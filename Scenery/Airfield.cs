using System;
using System.Collections.Generic;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class CircuitWorld
{
    // The opening creates and frees temporary worlds at every replay. Keep
    // the immutable import wrappers with the main world across that gap.
    // Instances, lighting and transforms remain local to each venue.
    internal sealed class VenueImports
    {
        internal PackedScene? Airliner,Crane,Seats,Convention,Eucalyptus;
        // A material can release its last native shader reference on the
        // finalizer thread. Keep immutable programs with the venue imports
        // while each world owns its lighting, weather and crowd parameters.
        internal Shader? SkyShader,RoadShader,CometShader,FenceShader,FlagShader,CityShader,SeatProgram,ShaftShader;
        internal ImageTexture? Windows;
        internal Texture2D? Aggregate, Slabs, Cracks, Grass, Surfaces;
    }
    internal VenueImports Imports { get; init; } = new();

    private const uint Alloy = 0xc9d2d6, Glass = 0x35647b, TaxiYellow = 0xf0b73d;
    private readonly List<Transform3D> _aircraftSpots = new(16);
    private MultiMesh? _aircraft;
    private Transform3D _aircraftLocal;

    // A fixed site, not a row of buildings following the racing line. All layouts
    // share the terminal, tower and both runway ends, including in the plan view.
    // One instanced draw for aircraft, all other assets go into the road batch.
    private void DrawAirfield(bool fast)
    {
        var terminal = new V(-56,0);
        if (AirfieldSite(terminal,480,276))
        {
            RegisterBuilding(terminal,V.UnitX*211,V.UnitY*34);
            _batch.Flat(terminal,V.UnitX,480,276,-.39f,0x87908e,1);
            if (!fast && !_economy) ApronSeams(terminal);
            Concourse(terminal,fast || _economy);
        }
        var tower = new V(271,8);
        if (AirfieldSite(tower,96,88))
        {
            V Base(int i)=>tower+18*new V(MathF.Cos(i*MathF.Tau/12),MathF.Sin(i*MathF.Tau/12));
            for(int i=0;i<12;i++)
                _clearance.Fixtures.Add(new(Base(i),Base(i+1),BarrierMaterial.Concrete,Deck:-1));
            ControlTower(tower);
            SetFlyoverSite("Heathrow control tower",tower,86);
        }
        ServiceRoad(new V(-389,-90),V.UnitX,196);
        ServiceRoad(new V(358,-40),V.UnitX,400);

        for (int side=-1;side<=1;side+=2)
        {
            float y = side<0 ? Heathrow.North : Heathrow.South;
            RunwayEnd(new V(-1390,y), V.UnitX);
            RunwayEnd(new V(1390,y), -V.UnitX);
            for (int end=-1;end<=1;end+=2)
                ServiceRoad(new V(1390*end,y+side*54),V.UnitY,80);
            // A disused deck is only visible when the entire strip is free.
            // Never extend a paved run-off into the grass beside a live straight.
            var strip = new V(0,y);
            if (AirfieldSite(strip,2560,60))
            {
                _batch.Flat(strip,V.UnitX,2560,60,-.39f,0x646e76,1);
                for (int x=-1248;x<=1248;x+=48)
                    _batch.Flat(strip+V.UnitX*x,V.UnitX,24,1.3f,-.32f,Alloy);
            }
            var taxi = new V(0,y+side*94);
            if (AirfieldSite(taxi,2850,30))
            {
                _batch.Flat(taxi,V.UnitX,2850,30,-.39f,0x727d80,1);
                _batch.Flat(taxi,V.UnitX,2850,.52f,-.33f,TaxiYellow);
                for(int end=-1;end<=1;end+=2)
                {
                    V label=taxi+new V(1125*end,-side*11);
                    TaxiDirection(label,V.UnitY*side,side<0?"N":"S",RunwayCode(side,end));
                    Windsock(taxi+new V(653*end,side*10));
                }
                for (int x=-1400;x<=1400;x+=100)
                {
                    var lamp = taxi+new V(x,-side*14);
                    Box(lamp,V.UnitX,1.3f,1.3f,-.41f,.4f,0x2d3e51);
                    Box(lamp,V.UnitX,.9f,.9f,.4f,1.05f,0x78cdff);
                }
            }
            for (int i=-2;i<=2;++i)
            {
                var hall = new V(i*520+side*124,side*612);
                if (!AirfieldSite(hall,242,116)) continue;
                Hangar(hall,side,i%2==0);
                ServiceRoad(hall+new V(66,-side*66),V.UnitY,32);
            }
        }
        if (AirfieldSite(new V(600,-100),242,116))
            Hangar(new V(600,-100),-1,true);
        if (AirfieldSite(new V(-510,-90),242,116))
            Hangar(new V(-510,-90),-1,false);
    }

    private void ServiceRoad(V p,V f,float length)
    {
        if (!AirfieldSite(p,f.X!=0 ? length : 16,f.Y!=0 ? length : 16)) return;
        _batch.Flat(p,f,length,16,-.44f,0x7d8788,1);
        _batch.Flat(p,f,length,.6f,-.41f,TaxiYellow);
    }

    // Edited copies can reroute a corner or add banking. Retire a site if the
    // new corridor needs it, or if its apron would cut across a slope.
    private bool AirfieldSite(V centre,float length,float width)
    {
        if (!_clearance.Fits(centre,V.UnitX,length+96,width+96) ||
            !ClearOfProps(centre,V.UnitX,length,width)) return false;
        float height = _terrain.Ground(centre,out _);
        for (int i=-1;i<=1;i++)
        for (int j=-1;j<=1;j++)
        {
            V sample = centre+new V(i*length*.5f,j*width*.5f);
            if (Math.Abs(_terrain.Ground(sample,out _)-height)>.08f) return false;
        }
        _batch.Align(new Sample { Height = height });
        return true;
    }

    private void RunwayEnd(V p,V f)
    {
        if (!AirfieldSite(p,220,60)) return;
        V r = Right(f);
        _batch.Flat(p,f,220,60,-.39f,0x646e76,1);
        _batch.Flat(p-f*78,f,3,58,-.32f,Edge);
        Stencil(p+f*62,f,-.27f,9.3f,RunwayCode(p.Y,p.X),0xd6d2c8,true);
        for (int side=-1;side<=1;side+=2)
        {
            _batch.Flat(p+r*(side*29),f,220,1,-.32f,Alloy);
            for (int i=0;i<6;i++)
                _batch.Flat(p-f*52+r*(side*(4+4*i)),f,34,2.5f,-.32f,Edge);
            // A yellow closure cross between the threshold and aiming blocks.
            _batch.Flat(p+f*10,V.Normalize(f+r*side),40,4,-.31f,TaxiYellow);
            _batch.Flat(p+f*72+r*(side*16),f,30,5,-.32f,Alloy);
        }
        if (!_economy) ApproachLights(p,f,r);
    }

    private void ControlTower(V p,bool onApron=true,float yaw=0)
    {
        if (onApron)
        {
            _batch.Flat(p,V.UnitX,96,88,-.39f,0x879291,1);
            _batch.Flat(p+new V(12,16),V.Normalize(new V(3,4)),62,15,-.31f,0x5d686b,-1);
        }
        V Axis(int i,int sectors) => new(MathF.Cos(i*MathF.Tau/sectors+yaw),MathF.Sin(i*MathF.Tau/sectors+yaw));
        void Ring(float lo,float hi,float near,float far,uint colour,int faces=12)
        {
            for (int i=0;i<faces;i++)
            {
                V a = Axis(i,faces), b = Axis(i+1,faces);
                _batch.Quad(_batch.Aligned(p+a*near,lo),_batch.Aligned(p+a*far,hi),
                    _batch.Aligned(p+b*far,hi),_batch.Aligned(p+b*near,lo),colour,
                    shade:.81f-.13f*(a.X+a.Y));
            }
        }
        // Triangular, sectional mast above an annular equipment house.
        Ring(-.48f,5,18,18,Glass);
        Ring(5,6,18,18.3f,Alloy);
        Ring(6,7,18.3f,7,0x465964);
        Ring(6.7f,68,6.6f,6.6f,0xb7b9b4,3);
        for (int i=0;i<3;i++)
        {
            V axis=Axis(i,3);
            Box(p+axis*5.7f,axis,1.7f,2,6,68,i==2 ? Glass : 0x738a96u);
            Brace(p+axis*16,6,p+axis*5.5f,47,.34f,0xab9f92);
            Brace(p+axis*4,55,p+axis*11.7f,68,1.12f,0xb03036);
        }
        for(int level=18;level<67;level+=12)
            Ring(level,level+.45f,6.79f,6.79f,0x74808a,3);
        Ring(61,67,5.6f,11.8f,Alloy);
        Ring(67,70,11.8f,12.5f,0xc5293b);
        Ring(70,77,12.5f,15,0x234761);
        for (int i=0;i<12;i++)
        {
            V axis=Axis(i,12);
            Brace(p+axis*12.6f,70,p+axis*15.1f,77,.36f,i%3==0 ? 0x9aadb8u:0x172b3au);
            if (i%2==0) Box(p+axis*12,axis,.22f,.22f,78,82+i%3,0x5f6870);
        }
        Ring(77,78.5f,15,16,0x202c3e);
        Ring(78.5f,80,16,10,Edge);
        Ring(80,80.1f,10,0,Alloy);
        Box(p,V.UnitX,1.2f,1.2f,80,86,0x495663);
        Box(p,V.UnitX,1.5f,1.5f,86,87,Red);
    }

    // Two perpendicular ribbons keep slender members visible from both ends.
    private void Brace(V foot,float low,V head,float high,float width,uint paint)
    {
        var a=_batch.Aligned(foot,low);
        var b=_batch.Aligned(head,high);
        var x=Vector3.Right*(width*.5f);
        var z=Vector3.Back*(width*.5f);
        _batch.Quad(a-x,a+x,b+x,b-x,paint);
        _batch.Quad(a-z,a+z,b+z,b-z,paint,shade:.79f);
    }

    private void Concourse(V p,bool fast)
    {
        Box(p,V.UnitY,68,422,-.5f,6,Alloy);
        Box(p,V.UnitY,66,420,6,20,Glass);
        // Twenty-one bays of the long-span Terminal 5 roof, compressed across
        // the gates on this fictional layout. Rain stains collect at the ends.
        Vector3 Roof(float x,float s,float lift=0) =>
            _batch.Aligned(p+new V(x,s*39),lift+20+11*(1-s*s));
        for (int k=-5;k<5;k++)
        {
            float a = k*.2f, b = (k+1)*.2f;
            _batch.Quad(Roof(-215,a),Roof(215,a),Roof(215,b),Roof(-215,b),
                k is -3 or 2 ? 0x6e96aau : Alloy,shade:.93f-a*.1f);
            for (int end=-1;end<=1;end+=2)
            {
                var sill=p+V.UnitX*(210*end);
                _batch.Quad(_batch.Aligned(sill+V.UnitY*(39*a),19.8f),Roof(end*210,a),
                    Roof(end*210,b),_batch.Aligned(sill+V.UnitY*(39*b),19.8f),
                    k%2==0?0x4f7082u:0x476879u);
                if (!fast && k!=-5)
                    Brace(sill+V.UnitY*(39*a),20,sill+V.UnitY*(39*a),20+11*(1-a*a),.71f,Alloy);
            }
            if (fast) continue;
            for (int x=-210;x<=210;x+=20)
            {
                _batch.Quad(Roof(x-.62f,a,.5f),Roof(x+.62f,a,.5f),Roof(x+.62f,b,.5f),Roof(x-.62f,b,.5f),Edge);
                if (Math.Abs(k)>2 && x%3!=0)
                    _batch.Quad(Roof(x-2,a,.29f),Roof(x-.68f,a,.29f),Roof(x-.68f,b,.29f),Roof(x-3,b,.29f),0xa7a599);
            }
        }
        for (int side=-1;side<=1;side+=2)
        {
            V outwards = V.UnitY*side;
            for(int j=-10;j<=10;j++)
            {
                V foot=p+outwards*38+V.UnitX*(20*j);
                Brace(foot,-.4f,foot,11,1.36f,0x818e94);
                Brace(foot,10,foot+V.UnitX*5,20,1.13f,Alloy);
                Brace(foot,10,foot-V.UnitX*5,20,1.13f,Edge);
                if (!fast && j%4==0) Box(foot,V.UnitX,1.42f,1.4f,-.38f,2.1f,0x816352);
            }
            // Reflective panes with dark mullions at each gate. A pair of
            // continuous rails avoids hundreds of individually boxed windows.
            for (int j=-29;j<=29;j++)
            {
                var pane = p+outwards*33.2f+V.UnitX*(7*j);
                _batch.Quad(_batch.Aligned(pane-V.UnitX*3,7),_batch.Aligned(pane+V.UnitX*3,7),
                    _batch.Aligned(pane+V.UnitX*3,20),_batch.Aligned(pane-V.UnitX*3,20),
                    j%3==0 ? 0x598294u : 0x4d768bu);
            }
            Box(p+outwards*33.8f,V.UnitY,1,421,12.4f,13.2f,Alloy);
            Box(p+outwards*34,V.UnitY,2,422,19,20,0x324855);
            for (int k=-2;k<=2;k++)
            {
                V gate = p+V.UnitX*(k*85);
                Box(gate+outwards*34,V.UnitY,3,5,0,20,Edge);
                // Offset the bridge to the cabin door, clear of the nose.
                V bridge = gate+V.UnitX*(side*10);
                Box(bridge+outwards*51,V.UnitX,5,38,5,9,Alloy);
                Box(bridge+outwards*71-V.UnitX*(side*2),V.UnitY,5,10,5,9,0x37434e);
                Box(bridge+outwards*51,V.UnitX,5.25f,35,6.2f,8,Glass);
                Box(bridge+outwards*69,V.UnitX,2,3,-.4f,5,0x515e68);
                Box(bridge+outwards*69,V.UnitX,4,4,-.4f,1,0x263344);
                DockingSign(gate,outwards,k+2+(side==1?0:5));
                if (!fast) JetBridge(bridge,outwards,side);
                _batch.Flat(gate+outwards*99,V.UnitY,76,.84f,-.33f,TaxiYellow);
                for (int j=-1;j<=1;j+=2)
                    _batch.Flat(gate+outwards*87+V.UnitX*(j*35),V.UnitY,83,.85f,-.33f,Edge);
                if (!fast) ApronKit(gate+outwards*58-V.UnitX*(side*18),V.UnitX*side,k);
                if ((k+side)%3==0)
                    RegionalStand(gate+outwards*104,V.Normalize(-outwards+V.UnitX*.28f));
                else JetStand(gate+outwards*93,-outwards);
            }
        }
    }

    void RegisterBuilding(V p,V x,V y)
    {
        for(int s=-1;s<=1;s+=2)
        {
            _clearance.Fixtures.Add(new(p+s*x-y,p+s*x+y,BarrierMaterial.Concrete,Deck:-1));
            _clearance.Fixtures.Add(new(p+s*y-x,p+s*y+x,BarrierMaterial.Concrete,Deck:-1));
        }
    }

    private void Hangar(V p,int side,bool occupied)
    {
        V outwards = V.UnitY*side;
        _batch.Flat(p,V.UnitX,242,116,-.39f,0x8c9393,1);
        V centre=p+outwards*17-V.UnitX*46;
        RegisterBuilding(centre-outwards*.5f,V.UnitX*66,outwards*36.5f);
        HangarBuilding(centre,-outwards,occupied);
        if (!_economy) Refueller(p-V.UnitX*54-outwards*40,V.UnitX*side);
        if (occupied) JetStand(p+V.UnitX*66,V.UnitX);
        else RegionalStand(p+V.UnitX*61,V.Normalize(-outwards-V.UnitX*.42f));
    }

    private void ApronKit(V p,V f,int gate)
    {
        // A stranded baggage train. Some bays still have mobile boarding
        // stairs, others have only a disconnected cart on the stained apron.
        V r=Right(f);
        _batch.Flat(p-r,V.Normalize(f+r*.11f),12,2.4f,-.27f,0x777974);
        _batch.Flat(p+r*2,V.Normalize(f-r*.28f),6,.74f,-.28f,0x736b5b);
        void Chassis(V axle,float length)
        {
            Box(axle+f*(length*.32f),f,.83f,2.48f,-.4f,.42f,0x192630);
            Box(axle-f*(length*.32f),f,.83f,2.48f,-.4f,.42f,0x192630);
            Box(axle,f,length,2.32f,.11f,.58f,0x786052);
        }
        Chassis(p,4.7f);
        Box(p,f,4.7f,2.35f,.48f,1.21f,TaxiYellow);
        Box(p+f*.42f,f,2.12f,2.19f,1.21f,2.45f,0x375667);
        Box(p+f*.42f,f,2.33f,2.3f,2.45f,2.71f,Alloy);
        Box(p+f*.42f,f,.46f,.49f,2.71f,3.04f,0xee762a);
        if (gate%2==0)
        {
            V stairs=p-f*8;
            Chassis(stairs,7.8f);
            for (int i=0;i<9;++i)
                Box(stairs+f*(i*.84f-3.36f),f,.84f,1.91f,.53f,.8f+i*.53f,Alloy);
            for (int s=-1;s<=1;s+=2)
            {
                V rail=stairs+r*(s*.98f);
                Brace(rail-f*3.36f,1.7f,rail+f*3.36f,5.94f,.18f,TaxiYellow);
                Box(rail+f*3.36f,f,.16f,.16f,5,5.94f,0xa88253);
                Box(rail-f*3.36f,f,.16f,.16f,.7f,1.7f,0xa88253);
            }
        }
        else
        {
            V cart=p-f*6;
            Chassis(cart,4);
            Box(cart,f,3.84f,2.17f,.58f,2.43f,0xb1a288);
            Box(cart,f,2.25f,2.19f,.81f,2.43f,0x3e4f54);
        }
    }

    private void HangarBuilding(V centre,V front,bool occupied)
    {
        Box(centre,front,72,132,-.46f,23,Alloy);
        Box(centre,front,74,134,23,25,occupied ? 0xd0d5d2u : 0xb5c3c6u);
        for (int i=-2;i<=2;i++)
            _batch.Flat(centre+Right(front)*(26*i),front,49,6,25.25f,0x7793a4);
        Box(centre+front*36,front,2,118,-.42f,18,0x384551);
        Box(centre+front*37,front,1,118,18,21,occupied ? Red : Glass);
        for (int i=-2;i<=2;i++)
            Box(centre+front*37+Right(front)*(i*20),front,2,1.6f,-.42f,18,Alloy);
        if (_economy) return;
        // Rust runs from failed joints in the door header, skylights and
        // sliding steel panels. Keep face offsets clear of the door leaves.
        V r=Right(front);
        for (int i=-5;i<=5;i++)
        {
            V seam=centre+r*(i*10+4);
            V high=seam+front*37.2f;
            float drip=5+Math.Abs(i*7)%11;
            _batch.Quad(_batch.Aligned(high-r*.6f,18),_batch.Aligned(high+r*.75f,18),
                _batch.Aligned(high+r*.23f,drip+3),_batch.Aligned(high-r*.12f,drip),0x6a5341);
            if (i%2!=0) _batch.Flat(seam+front*26,front,19,2.8f,25.13f,0x9b9589);
        }
    }

    private void JetStand(V p,V f,float width=1,float length=1)
    {
        var basis = new Basis(At(Right(f)*width,0),Vector3.Up,At(-f*length,0));
        _aircraftSpots.Add(new Transform3D(basis,_batch.Aligned(p,-.39f)));
        _batch.Flat(p+new V(1,2),f,58,8,-.25f,0x667074,-1);
    }

    private void ParkAircraft()
    {
        ParkRegionals();
        if (_aircraftSpots.Count==0)
        {
            if (_aircraft is { InstanceCount: >0 })
            {
                _aircraft.VisibleInstanceCount = -1;
                _aircraft.InstanceCount = 0;
            }
            return;
        }
        if (_aircraft == null)
        {
            // Comet is exported as one vertex-coloured mesh, gear down,
            // nose pointing along -Z. Keep any imported root transforms.
            const string model = "res://Assets/Heathrow/Comet.glb";
            if (!ResourceLoader.Exists(model)) return;
            Imports.Airliner??=GD.Load<PackedScene>(model);
            var scene = Imports.Airliner.Instantiate<Node3D>();
            try
            {
                var parts = scene.FindChildren("*","MeshInstance3D",true,false);
                var part = scene as MeshInstance3D ?? (parts.Count==1 ? parts[0] as MeshInstance3D : null);
                if (part==null) return;
                _aircraftLocal = part.Transform;
                for (Node? node=part.GetParent();node is Node3D parent;node=parent.GetParent())
                    _aircraftLocal = parent.Transform*_aircraftLocal;
                _aircraft = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=part.Mesh };
                _aircraftPaint=new ShaderMaterial { Shader = Imports.CometShader ??= new Shader { Code=CometPaint } };
                ApplyDecorations(_aircraftPaint);
                AddChild(new MultiMeshInstance3D {
                    Name="Comet", Multimesh=_aircraft,
                    MaterialOverride=_aircraftPaint
                });
            }
            finally { scene.Free(); }
        }
        if (_aircraft == null) return;
        if (_aircraft.InstanceCount<_aircraftSpots.Count)
            _aircraft.InstanceCount = _aircraftSpots.Count;
        _aircraft.VisibleInstanceCount = _aircraftSpots.Count;
        for (int i=0;i<_aircraftSpots.Count;i++)
            _aircraft.SetInstanceTransform(i,_aircraftSpots[i]*_aircraftLocal);
    }

    // Comet's vertex colours separate its navy tail and red cheatline from
    // the neutral airframe, glass and gear. Change only painted panels. Index
    // by parking position to keep each gate consistent across route switches.
    private const string CometPaint = """
        shader_type spatial;
        """ + "\n" + DecorationShader + "\n" + """
        varying vec2 xz;
        void vertex() {
            xz=(MODEL_MATRIX*vec4(VERTEX,1.)).xz;
            vec3 paint = COLOR.rgb;
            float slot = mod(floor(MODEL_MATRIX[3].x / 81.) + floor(MODEL_MATRIX[3].z / 80.),3.);
            if (slot>.5) {
                if (paint.b>paint.g*2.7 && paint.b>paint.r*5. && paint.b>.07) {
                    paint = slot<1.5 ? vec3(.012,.19,.21) : vec3(.38,.018,.05);
                } else if (paint.r>.48 && paint.g<.12 && paint.b<.12) {
                    paint = slot<1.5 ? vec3(.012,.55,.42) : vec3(.04,.04,.16);
                }
            }
            COLOR.rgb = paint*vec3(.67,.70,.74);
        }
        void fragment() {
            if(scenery_grid.z>0. && scenery(xz).r>.25) discard;
            ALBEDO = OUTPUT_IS_SRGB ? pow(COLOR.rgb,vec3(1./2.2)) : COLOR.rgb;
            ROUGHNESS = .68;
        }
        """;
}
