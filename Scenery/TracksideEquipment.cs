using Godot;
using System;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Trackside
{
    public DistanceBoard[] Boards { get; private set; } = [];
    public bool BoardDown(int i) => (uint)i < _impacts.Length && _impacts[i].Broken;

    private struct Impact
    {
        public bool Broken;
        public float Time, Energy, Direction;
        public V Travel;
    }

    private Impact[] _impacts = [];
    private int[] _leftSlots = [];
    private int _moving;
    private readonly ShaderMaterial _signPaint = new();
    private readonly MultiMesh[] _panels = new MultiMesh[4];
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
        if (_bridge == null)
        {
            _signPaint.Shader = new Shader { Code=EquipmentShader };
            for (int i=0; i<=3; ++i) _panels[i] = Instances("BrakingPanel"+i, BoardPiece(i));
            _bridge = Instances("StartSignals", StartSignals());
            _marshals = Instances("MarshalPosts", MarshalPost());
        }
        Boards = TrackEquipment.Markers(c, layout);
        _impacts = new Impact[Boards.Length];
        _leftSlots = new int[Boards.Length];
        Span<int> counts = stackalloc int[4];
        counts.Clear();
        counts[0] = Boards.Length;
        for (int i=0; i<Boards.Length; ++i) _leftSlots[i] = counts[Boards[i].Metres/100]++;
        for (int i=0; i<4; ++i) Reserve(_panels[i],counts[i]);

        bool bridge = c.Closed && layout.Length > 100;
        Reserve(_bridge, bridge ? 1 : 0);
        if (bridge)
        {
            var s = TrackEquipment.Gantry(layout);
            _bridgeFrame=new Transform3D(SignBasis(s.Tangent),Point(s.Position,s.Height-s.Grade*.9f));
            _bridge.SetInstanceTransform(0,_bridgeFrame);
        }
        // The bridge always carries two flag displays. Repeat them on the
        // braking approach, 43 m beyond the last distance board.
        Reserve(_marshals, Boards.Length);
        _postFrames.Clear();
        if (layout.Pit.Length>1)
        {
            foreach (var b in Boards)
            {
                if (b.Metres != 100) continue;
                V right = SurfaceMap.Right(b.Forward)*b.Side;
                V p = b.Position + b.Forward*43 + right*.88f;
                if (!clear.Fits(p,b.Forward,1,2.1f)) continue;
                var heading = V.Normalize(b.Forward+right*.13f);
                var frame = new Transform3D(SignBasis(heading),Point(p,terrain.HeightAt(p)-.48f));
                _marshals.SetInstanceTransform(_postFrames.Count,frame);
                _postFrames.Add(frame);
            }
        }
        _marshals.VisibleInstanceCount = _postFrames.Count;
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
        Array.Clear(_impacts);
        _moving = 0;
        for (int i=0; i<Boards.Length; ++i) PoseBoard(i);
        UpdateEquipment(0,0,false,"");
    }

    /// <summary>One swept collision test per physics tick. Returns the distance label once per hit.</summary>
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
                Direction=V.Dot(direction,b.Forward)<0 ? 1 : -1
            };
            ++_moving;
            return b.Metres;
        }
        return 0;
    }

    public void UpdateEquipment(float dt, int redLights, bool green, string flag)
    {
        if (_bridge == null) return;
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
        if (_moving == 0 || dt <= 0) return;
        for (int i=0; i<_impacts.Length; ++i)
        {
            ref var impact = ref _impacts[i];
            if (!impact.Broken || impact.Time>=1.6f) continue;
            impact.Time += dt;
            PoseBoard(i);
            if (impact.Time>=1.6f) --_moving;
        }
    }

    private void PoseBoard(int i)
    {
        var b = Boards[i];
        var hit = _impacts[i];
        var right = SurfaceMap.Right(b.Forward);
        var basis = SignBasis(b.Forward);
        for (int part=0; part<2; ++part)
        {
            // A narrow support and a wider two-digit section shear apart.
            int sign = part==0 ? -1 : 1;
            float offset = part==0 ? -.88f : .48f;
            V p = b.Position+right*offset;
            float height = 1.25f;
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
                height = .12f + 1.13f*Math.Abs(MathF.Cos(spin)) + 4.905f*t*(flight-t) + .38f*bounce;
                rotation = basis * new Basis(Vector3.Up,sign*(u+.2f*settle)*hit.Energy)
                    * new Basis(Vector3.Right,spin);
            }
            float ground = terrain.HeightAt(p) - .47f;
            if (hit.Broken && Math.Abs(V.Dot(p-b.Position,right)+b.Side*TrackEquipment.Verge)<2.4f)
                ground += .55f;
            int mesh = part==0 ? b.Metres/100 : 0;
            _panels[mesh].SetInstanceTransform(part==0 ? _leftSlots[i] : i,
                new Transform3D(rotation,Point(p,ground+height)));
        }
    }
}
