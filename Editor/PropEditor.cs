using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    static readonly PropKind[] PropKinds = Enum.GetValues<PropKind>();
    Circuit? propCircuit;
    PropKind? propBrush = PropKind.Aircraft;
    float brushAngle;
    int propIndex = -1;
    bool movingProp;

    // Undo, redo and opening a different layout replace the entire circuit.
    // An index from the last layout must never edit an unrelated object.
    TrackProp? SelectedProp
    {
        get
        {
            if (propCircuit != track)
            {
                propCircuit = track;
                propIndex = -1;
                movingProp = false;
            }
            return propIndex >= 0 && propIndex < track.Props?.Count ? track.Props[propIndex] : null;
        }
    }

    void PickProp(PropKind? kind, int index = -1)
    {
        propCircuit = track;
        movingProp = false;
        propBrush = kind;
        propIndex = index;
        brushAngle = SelectedProp?.Angle ?? 0;
        QueueRedraw();
    }

    int PropAtPointer()
    {
        if (track.Props == null) return -1;
        int best = -1;
        float distance = float.PositiveInfinity;
        V p = Ground(pointer);
        for (int i=0; i<track.Props.Count; i++)
        {
            var prop = track.Props[i];
            var delta = p - new V(prop.X,prop.Y);
            float d = delta.LengthSquared();
            if (d>=distance) continue;
            var (width,depth) = PropPlacement.Size(prop.Kind);
            V axis = PropPlacement.Forward(prop.Angle);
            if (d*zoom*zoom>12*12 && (2*Math.Abs(V.Dot(delta,axis))>depth ||
                2*Math.Abs(delta.X*axis.Y-delta.Y*axis.X)>width)) continue;
            best = i;
            distance = d;
        }
        return best;
    }

    TrackProp? PropPreview()
    {
        var current = SelectedProp;
        if (!movingProp && PropAtPointer()>=0) return null;
        if ((movingProp ? current?.Kind : propBrush) is not { } kind) return null;
        V point = Snap(Ground(pointer),Input.IsKeyPressed(Key.Shift));
        return new TrackProp(kind,point.X,point.Y,brushAngle);
    }

    bool PropTerrain(TrackProp prop) => !PropPlacement.IsWater(prop.Kind) || world.LevelShore(prop,out _);

    bool PropFits(TrackProp prop) =>
        PropPlacement.Fits(prop,world.Clearance,layout) && PropPlacement.ClearOfObjects(prop,track,propIndex) &&
        PropTerrain(prop);

    void PropClick()
    {
        if (PropPreview() is not { } next) { PickProp(null,PropAtPointer()); return; }
        if (!movingProp && track.Props?.Count>=PropPlacement.Limit)
        {
            Notify("Object limit reached. Select a marker to move or delete it.");
            return;
        }
        if (!PropFits(next))
        {
            Notify(!PropTerrain(next) ? "Choose flatter ground for the shoreline" :
                "Leave room for the track, pits and other objects");
            return;
        }
        if (movingProp)
        {
            if (SelectedProp!=next) Change(()=>track.Props![propIndex]=next);
            PickProp(null,propIndex);
        }
        else
        {
            Change(()=>(track.Props ??= []).Add(next));
            PickProp(null,track.Props!.Count-1);
        }
    }

    void RotateProp(int degrees)
    {
        var current = SelectedProp;
        float next = (brushAngle+degrees+360)%360;
        if (!movingProp && current is { } placed)
        {
            var turn = placed with { Angle = next };
            if (!PropFits(turn)) { Notify("Move this object into clear space to rotate it"); return; }
            Change(()=>track.Props![propIndex]=turn);
        }
        brushAngle = next;
        QueueRedraw();
    }

    void MoveProp()
    {
        if (SelectedProp is not { } placed) return;
        brushAngle = placed.Angle;
        movingProp = !movingProp;
        QueueRedraw();
    }

    void DeleteProp()
    {
        if (SelectedProp==null) return;
        Change(()=>track.Props!.RemoveAt(propIndex));
        PickProp(null);
    }

    bool PropKey(Key key)
    {
        switch (key)
        {
            case Key.Delete: case Key.Backspace: DeleteProp(); break;
            case Key.M: MoveProp(); break;
            case Key.Q: RotateProp(15); break;
            case Key.R: RotateProp(-15); break;
            default: return false;
        }
        return true;
    }

    void DrawPropPanel(float x,float y,float width)
    {
        var current = SelectedProp;
        float half = (width-8)/2;
        Label("OBJECTS",x,y+11,12,Dim,bold);
        Label($"{track.Props?.Count ?? 0} / {PropPlacement.Limit}",x+width,y+11,13,Text,bold,1);
        for (int i=0;i<=PropKinds.Length;i++)
        {
            PropKind? kind = i<PropKinds.Length ? PropKinds[i] : null;
            var area = new Rect2(x+i%2*(half+8),y+25+i/2*31,half,27);
            Button(area,kind?.ToString() ?? "Select",()=>PickProp(kind),primary:propBrush==kind);
        }
        Line(x,y+152,x+width,y+152,Divider);
        bool active = current!=null || propBrush!=null;
        if ((current?.Kind ?? propBrush) is { } item)
        {
            var (w,d) = PropPlacement.Size(item);
            Label(item.ToString(),x,y+168,15,Text,bold);
            Label($"{w} × {d} m",x+width,y+168,13,Dim,medium,1);
        }
        else Label("Click a marker to edit it",x,y+168,14,Text,bold);
        float turn = (width-62)/2;
        Button(new(x,y+187,turn,32),"Left 15°",active?()=>RotateProp(15):null,hint:"Rotate left  ·  Q");
        Button(new(x+width-turn,y+187,turn,32),"Right 15°",active?()=>RotateProp(-15):null,hint:"Rotate right  ·  R");
        Label(active?$"{Number((360-brushAngle)%360)}°":"–",x+width/2,y+203,14,High,bold,.5f);
        Button(new(x,y+227,half,32),movingProp?"Cancel move":"Move",current!=null?MoveProp:null,hint:"Move  ·  M");
        Button(new(x+half+8,y+227,half,32),"Delete",current!=null?DeleteProp:null,hint:"Remove object  ·  Delete");
        bool blocked = current is { } placed && !PropFits(placed);
        bool water=(current?.Kind ?? propBrush) is PropKind.Pond or PropKind.Lake;
        string tip = water && (movingProp || propBrush!=null) ? "Pick level ground away from bends" :
            movingProp ? "Click a clear spot to move" : propBrush!=null ? "Click the map to place" :
            blocked ? "Obstructed · move to show" : "Click another marker to select";
        Label(tip,x,y+279,14,blocked ? Warning : Text,bold,limit:width);
        Label("Q / R   Rotate     Shift   Snap to grid",x,y+300,13,Dim,limit:width);
        Button(new(x,y+320,width,36),"Done",()=>{ PickProp(null); SetMode(Mode.Edit); });
    }

    void DrawPropMarkers()
    {
        _ = SelectedProp;
        bool onMap = Canvas.HasPoint(pointer) && dialog==Dialog.None && drag==Drag.None && Hit(pointer)==null;
        int hovered = onMap && !movingProp ? PropAtPointer() : -1;
        if (track.Props is { } placed)
            for (int i=0;i<placed.Count;i++)
            {
                var prop = placed[i];
                bool visible = world.VisibleProp(prop);
                Marker(prop,i==propIndex || i==hovered,visible);
            }
        if (onMap && PropPreview() is { } preview)
            Marker(preview,true,(movingProp || (track.Props?.Count ?? 0)<PropPlacement.Limit) && PropFits(preview));

        void Marker(TrackProp prop,bool active,bool valid)
        {
            Vector2 p = Project(new V(prop.X,prop.Y));
            var (width,depth) = PropPlacement.Size(prop.Kind);
            if (!Canvas.Grow((width+depth)*zoom*.5f+20).HasPoint(p)) return;
            Vector2 axis = Screen(PropPlacement.Forward(prop.Angle)), side = new(-axis.Y,axis.X);
            var f = axis*depth*zoom*.5f;
            var r = side*width*zoom*.5f;
            var tint = valid ? active ? High : White : Warning;
            Vector2[] outline;
            if (PropPlacement.IsWater(prop.Kind))
            {
                const int segments=32;
                outline=new Vector2[segments];
                for (int i=0;i<segments;i++)
                {
                    var shore=PropPlacement.Shore(prop.Kind,i*MathF.Tau/segments);
                    outline[i]=p+r*shore.X+f*shore.Y;
                }
                if (valid) tint=active ? High : new Color("72d3df");
            }
            else outline=[p+f+r,p-f+r,p-f-r,p+f-r];
            DrawColoredPolygon(outline,new Color(tint,active?.24f:.12f));
            DrawPolyline(outline,tint,active?2:1,true);
            DrawLine(outline[^1],outline[0],tint,active?2:1,true);
            if (active)
            {
                var tip = p+axis*Math.Max(18,depth*zoom*.5f);
                DrawColoredPolygon([tip,tip-axis*6+side*5,tip-axis*6-side*5],tint);
            }
            Dot(p,11,tint);
            Dot(p,9,Shade);
            string mark = prop.Kind==PropKind.Tree ? "Tr" : prop.Kind.ToString()[..1];
            Label(mark,p.X,p.Y,11,White,bold,.5f);
        }
    }
}
