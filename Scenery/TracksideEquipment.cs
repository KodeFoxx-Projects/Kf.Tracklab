using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Trackside
{
    public DistanceBoard[] Boards { get; private set; } = [];
    public bool BoardDown(int i) => (uint)i < _impacts.Length && _impacts[i].Broken;
    internal readonly List<V> ConePositions=new();
    public bool ConeDown(int i) => (uint)i < _coneHits.Length && _coneHits[i].Broken;

    private struct Impact
    {
        public bool Broken;
        public bool Cleared, OnRoad;
        public int FirstChip;
        public float Time, Energy, Direction;
        public V Travel;
    }

    private Impact[] _impacts = [];
    private Impact[] _coneHits = [];
    private MultiMesh _cones=null!;
    private int[] _panelSlots = [];
    private int _moving;
    private readonly ShaderMaterial _signPaint = new();
    private readonly MultiMesh[] _panels = new MultiMesh[8];
    internal bool StripedBoards { get; private set; }
    private MultiMesh _bridge = null!, _marshals = null!;
    private Transform3D _bridgeFrame;
    private readonly List<Transform3D> _postFrames = new();
    private int _redCount = -1, _flagMode = -1;
    private bool _go;

    private static Basis SignBasis(V forward) =>
        new(Point(SurfaceMap.Right(forward)), Vector3.Up, Point(-forward));

    private MultiMesh Instances(string name, Mesh mesh)
    {
        var buffer = new MultiMesh { TransformFormat=MultiMesh.TransformFormatEnum.Transform3D, Mesh=mesh };
        AddChild(new MultiMeshInstance3D { Name=name, Multimesh=buffer });
        return buffer;
    }

    private static void Reserve(MultiMesh mesh, int count)
    {
        if (mesh.InstanceCount < count) mesh.InstanceCount = count;
        mesh.VisibleInstanceCount = count;
    }

    private void BuildEquipment(Circuit c, Layout layout)
    {
        // Use the fitted two-piece boards and closed service shelters at the
        // modern venues. The live Monza banking belongs to other editions.
        bool fitted=c.Name=="Spa-Francorchamps" || c.VenueId is Antwerp.Id or Kyalami.Id ||
            c.VenueId==Monza.Id && !layout.HasBridge && Array.Exists(layout.Road,s=>s.Covered);
        if(fitted) ReadEquipment();
        fitted&=shells.Count==3 && bays.Count==3;
        bool styleChanged=fitted!=FittedBoards || StripedBoards!=(c.VenueId==Snetterton.Id);
        FittedBoards=fitted;
        StripedBoards=c.VenueId==Snetterton.Id;
        if (_bridge == null)
        {
            _signPaint.Shader = new Shader { Code=EquipmentShader };
            for (int i=0; i<8; ++i) _panels[i] = Instances("BrakingPanel"+i, BoardPiece(i/2,i%2==0));
            var chips=new SignMesh(_signPaint);
            chips.Box(0,0,0,.26f,.13f,.095f,0xfffdf1);
            _foam=Instances("BoardFoam",chips.Finish());
            _bridge = Instances("StartSignals", StartSignals());
            _marshals = Instances("MarshalPosts", MarshalPost());
            var cone=new SignMesh(_signPaint);
            cone.Cone();
            _cones=Instances("VergeCones",cone.Finish());
        }
        // Keep the live two-piece panels, hit boxes and damaged-board
        // transforms. Only swap the artwork when changing venue.
        else if(styleChanged)
        {
            for(int i=0;i<8;i++) _panels[i].Mesh=BoardPiece(i/2,i%2==0);
        }
        bool testGround=Lommel.IsTestGround(c);
        Boards = testGround ? [] : TrackEquipment.Markers(c, layout);
        ConePositions.Clear();
        foreach(var b in Boards)
        {
            if(b.Metres!=100) continue;
            V centre=b.Position-b.Forward*8;
            // Stay off the racing surface and the pit lane on tight layouts.
            if(Math.Abs(SurfaceMap.Project(layout.Road,centre).Offset)<c.Width*.5f+2.6f ||
               !clear.Fits(centre,b.Forward,.52f,.52f)) continue;
            ConePositions.Add(centre);
        }
        _coneHits=new Impact[ConePositions.Count];
        Reserve(_cones,ConePositions.Count);
        _impacts = new Impact[Boards.Length];
        _panelSlots = new int[Boards.Length];
        _boardRoad=layout.Road;
        _boardHalf=c.Width*.5f;
        Reserve(_foam,ChipsPerBoard*Boards.Length);
        Span<int> counts = stackalloc int[4];
        counts.Clear();
        for (int i=0; i<Boards.Length; ++i) _panelSlots[i] = counts[Boards[i].Metres/100]++;
        for (int i=0; i<8; ++i) Reserve(_panels[i],counts[i/2]);

        bool bridge = !testGround && c.Closed && layout.Length > 100;
        Reserve(_bridge, bridge ? 1 : 0);
        if (bridge)
        {
            var s = TrackEquipment.Gantry(layout);
            _bridgeFrame=new Transform3D(SignBasis(s.Tangent),Point(s.Position,s.Height-s.Grade*.9f));
            _bridge.SetInstanceTransform(0,_bridgeFrame);
        }
        AddMarshalPosts(c,layout);
        ServiceAccess(c,layout);
        PositionClock(terrain.PitDisplay);
        ResetEquipment();
    }

    /// <summary>Active LED glass in world space. Local +Z faces the approaching driver.</summary>
    public void CollectLensLights(Action<Vector3,Vector3,Color,float,float> emit)
    {
        bool panelsLit=_flagMode is >=1 and <=10;
        if (_bridge==null || (!_go && _redCount<=0 && !panelsLit) || !IsVisibleInTree()) return;
        var world=GlobalTransform;
        if (_bridge.VisibleInstanceCount>0)
        {
            var bridge=world*_bridgeFrame;
            var facing=bridge.Basis.Z.Normalized();
            var tint=_go ? new Color(.10f,1,.33f) : new Color(1,.067f,.023f);
            int count=_go ? 5 : _redCount;
            for (int i=0;i<count;i++)
                emit(bridge*StartGlass(i,_go),facing,tint,.50f,LensSize*.49f);
            if (panelsLit)
            {
                Panel(bridge,-1);
                Panel(bridge,1);
            }
        }
        if (panelsLit)
            foreach (var post in _postFrames) Panel(world*post,0);

        void Panel(Transform3D frame,int side)
        {
            var face=FlagGlass(side);
            var size=FlagSize(side);
            var normal=frame.Basis.Z.Normalized();
            // Sample illuminated regions of the shader pattern. The black
            // warning's thin border alone doesn't light up the whole panel.
            void Light(float u,float v,Color tint,float intensity,float radius)
            {
                var centre=face+new Vector3((u-.5f)*size.X,(v-.5f)*size.Y,0);
                emit(frame*centre,normal,tint,intensity,radius);
            }
            float r=size.Y*.5f;
            var yellow=new Color(1,.81f,.01f);
            switch (_flagMode)
            {
                case 1: Light(.5f,.5f,new(.04f,1,.34f),.36f,r); break;
                case 2: Light(.5f,.5f,yellow,.40f,r); break;
                case 3:
                    Light(.225f,.5f,yellow,.25f,size.X*.22f);
                    Light(.775f,.5f,yellow,.25f,size.X*.22f);
                    break;
                case 4: Light(.5f,.5f,new(1,.045f,.012f),.42f,r); break;
                case 5: Light(.5f,.5f,new(.045f,.54f,1),.36f,r); break;
                case 6: Light(3.5f/6,.625f,Colors.White,.18f,size.Y/8); break;
                case 7: Light(4.5f/7,.5f,new(1,.80f,.02f),.26f,size.X/14); break;
                case 8: Light(.5f,.5f,Colors.White,.36f,r); break;
                case 9: Light(.34f,.66f,Colors.White,.22f,size.Y*.23f); break;
                case 10: Light(.5f,.5f,new(1,.32f,.014f),.28f,size.Y*.32f); break;
            }
        }
    }

    public void ResetEquipment()
    {
        UpdateClock(null);
        Array.Clear(_impacts);
        Array.Clear(_coneHits);
        _foam.VisibleInstanceCount=0;
        DebrisOnRoad=false;
        _moving = 0;
        for (int i=0; i<Boards.Length; ++i) PoseBoard(i);
        for (int i=0; i<_coneHits.Length; ++i) PoseCone(i);
        UpdateEquipment(0,0,false,"");
    }

    /// <summary>One swept test per tick. Returns the distance label or −1 for a cone, once per hit.</summary>
    public int StrikeBoard(V previous, V position, V forward, float halfWidth, float halfLength, float speed)
    {
        if (speed < .25f) return 0;
        var delta = position-previous;
        float travel = delta.Length();
        if (travel > 12) return 0; // reset or teleport
        float reach = halfLength + halfWidth + 1.5f + travel;
        for (int i=0; i<Boards.Length; ++i)
        {
            ref readonly var b = ref Boards[i];
            if (_impacts[i].Broken || V.DistanceSquared(position,b.Position)>reach*reach ||
                !b.Struck(previous,position,forward,halfWidth,halfLength)) continue;
            V direction = travel > .0001f ? delta/travel : forward;
            _impacts[i] = new Impact
            {
                Broken=true, Travel=direction, Energy=Math.Clamp(speed/55f,.08f,1),
                FirstChip=_foam.VisibleInstanceCount,
                Direction=V.Dot(direction,b.Forward)<0 ? 1 : -1
            };
            _foam.VisibleInstanceCount+=ChipsPerBoard;
            PoseBoard(i);
            ++_moving;
            return b.Metres;
        }
        for(int i=0;i<_coneHits.Length;i++)
        {
            if(_coneHits[i].Broken) continue;
            V d=ConePositions[i]-position;
            if(d.LengthSquared()>reach*reach) continue;
            // Project the sweep into the car's local rectangle, padded by
            // the radius of the cone's base. A reset cannot roll a cone.
            float start=0,end=1;
            bool Overlaps(V axis,float radius)
            {
                float offset=V.Dot(d,axis),step=V.Dot(delta,axis);
                if(Math.Abs(step)<.00001f) return Math.Abs(offset)<=radius;
                float first=(-radius-offset)/step,last=(radius-offset)/step;
                start=Math.Max(start,Math.Min(first,last));
                end=Math.Min(end,Math.Max(first,last));
                return start<=end;
            }
            V right=SurfaceMap.Right(forward);
            if(!Overlaps(forward,halfLength+.25f) || !Overlaps(right,halfWidth+.25f)) continue;
            _coneHits[i]=new Impact { Broken=true, Travel=travel>.0001f ? delta/travel : forward,
                Direction=V.Dot(d,right)<0?-1:1, Energy=Math.Clamp(speed/46,.1f,1) };
            ++_moving;
            return -1;
        }
        return 0;
    }

    public void UpdateEquipment(float dt, int redLights, bool green, string flag)
    {
        if (_bridge == null) return;
        if(flag=="red") { green=false; redLights=5; }
        redLights = green ? 0 : Math.Clamp(redLights,0,5);
        if (_redCount != redLights || _go != green)
        {
            _redCount = redLights;
            _go = green;
            _signPaint.SetShaderParameter("red_count",redLights);
            _signPaint.SetShaderParameter("go",green);
        }
        int mode = flag switch
        {
            "green" => 1, "yellow" => 2, "double yellow" => 3, "red" => 4,
            "blue" => 5, "chequered" or "checkered" => 6, "striped" => 7, "white" => 8,
            "warning" => 9, "mechanical" => 10, "black" => 11, _ => 0
        };
        if (_flagMode != mode)
        {
            _flagMode = mode;
            _signPaint.SetShaderParameter("flag_mode",mode);
        }
        UpdateMarshals(mode,dt);
        if (_moving == 0 || dt <= 0) return;
        DebrisOnRoad=false;
        for (int i=0; i<_impacts.Length; ++i)
        {
            ref var impact = ref _impacts[i];
            if (!impact.Broken || impact.Cleared) continue;
            if(impact.Time<1.6f)
            {
                impact.Time += dt;
                PoseBoard(i);
                if (impact.Time>=1.6f) --_moving;
            }
            if(impact.OnRoad && !DebrisOnRoad) DebrisDistance=Boards[i].Distance;
            DebrisOnRoad|=impact.OnRoad;
        }
        for(int i=0;i<_coneHits.Length;i++)
        {
            ref var impact=ref _coneHits[i];
            if(!impact.Broken || impact.Time>=1.6f) continue;
            impact.Time+=dt;
            PoseCone(i);
            if(impact.Time>=1.6f) --_moving;
        }
    }

    private void PoseCone(int i)
    {
        var hit=_coneHits[i];
        V p=ConePositions[i];
        float height=.365f;
        var rotation=Basis.Identity;
        if(hit.Broken)
        {
            float air=.37f+.54f*hit.Energy, t=Math.Min(air,hit.Time);
            float u=t/air, rest=Math.Clamp((hit.Time-air)/.65f,0,1);
            float roll=u*Mathf.Pi*(hit.Energy>.48f?2.5f:.5f);
            p+=(hit.Travel*(.96f+4.4f*hit.Energy)+SurfaceMap.Right(hit.Travel)*hit.Direction*.87f)*(u+.23f*rest);
            rotation=SignBasis(hit.Travel)*new Basis(Vector3.Up,hit.Direction*(u+.77f*rest))*
                new Basis(Vector3.Right,-roll)*new Basis(Vector3.Back,hit.Direction*(u+rest)*Mathf.Tau);
            height=.365f*Math.Abs(MathF.Cos(roll))+.245f*Math.Abs(MathF.Sin(roll))+
                4.905f*t*(air-t)+.25f*MathF.Sin(rest*Mathf.Pi)*(1-rest);
        }
        _cones.SetInstanceTransform(i,new Transform3D(rotation,Point(p,terrain.HeightAt(p)-.47f+height)));
    }

    private void PoseBoard(int i)
    {
        var b = Boards[i];
        ref var hit = ref _impacts[i];
        hit.OnRoad=false;
        var right = SurfaceMap.Right(b.Forward);
        var basis = SignBasis(b.Forward);
        for (int part=0; part<2; ++part)
        {
            // A narrow support and a wider two-digit section shear apart.
            int sign = part==0 ? -1 : 1;
            float offset = b.Metres==50 ? sign*.68f : part==0 ? -.88f : .48f;
            V p = b.Position+right*offset;
            float height = 1.37f;
            var rotation = basis;
            if (hit.Broken)
            {
                float flight = .43f + hit.Energy*(part==0?.58f:.43f);
                float t = Math.Min(hit.Time,flight);
                float u = t/flight;
                float settle = Math.Clamp((hit.Time-flight)/.39f,0,1);
                float bounce = MathF.Sin(settle*MathF.PI)*(1-settle);
                float spin = hit.Direction*(u*MathF.PI*(part==0?1.5f:.5f) - .34f*bounce);
                float slip = (1.3f+hit.Energy*4.2f)*(u+.13f*settle);
                p += hit.Travel*slip + right*sign*(.26f+hit.Energy*.55f)*u;
                height = .125f + 1.245f*Math.Abs(MathF.Cos(spin)) + 4.905f*t*(flight-t) + .38f*bounce;
                rotation = basis * new Basis(Vector3.Up,sign*(u+.2f*settle)*hit.Energy)
                    * new Basis(Vector3.Right,spin);
            }
            float ground = hit.Broken?FoamGround(p,b.Distance,.72f,ref hit):terrain.HeightAt(b.Position)-.47f;
            int mesh = 2*(b.Metres/100)+part;
            _panels[mesh].SetInstanceTransform(_panelSlots[i],
                new Transform3D(rotation,Point(p,ground+height)));
        }
        if(hit.Broken) SprayFoam(b,ref hit);
    }
}
