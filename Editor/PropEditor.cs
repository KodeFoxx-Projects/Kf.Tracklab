using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    static readonly PropKind[] PropKinds=Enum.GetValues<PropKind>();
    Circuit? propCircuit;
    PropKind? propBrush;
    int propIndex=-1;
    float brushAngle;
    bool movingProp,aspectLock;
    enum PropGrip { Move, Width, Length, Rotate }
    PropGrip grip;
    TrackProp? draftProp;
    Vector2 gripStart;
    Vector2 toolCursor;

    TrackProp? SelectedProp
    {
        get
        {
            if(propCircuit!=track)
            {
                propCircuit=track;
                propIndex=-1;
                movingProp=false;
                draftProp=null;
                ClearRiver();
            }
            return propIndex>=0 && propIndex<track.Props?.Count ? track.Props[propIndex] : null;
        }
    }

    void PickProp(PropKind? kind,int index=-1)
    {
        ClearRiver();
        propCircuit=track;
        propBrush=kind;
        propIndex=index;
        brushAngle=SelectedProp?.Angle??0;
        movingProp=false;
        draftProp=null;
        ReturnToMap();
    }

    void OpenObjectTools()
    {
        SetMode(Mode.Props);
        toolCursor=Canvas.HasPoint(pointer)?pointer:MapCentre;
        keyboardFocus=!usingPad;
        targets.Clear();
        Open(Dialog.ObjectTools);
    }

    void ReturnToMap()
    {
        if(dialog==Dialog.ObjectTools)
        {
            Open(Dialog.None);
            pointer=toolCursor;
        }
        targets.Clear();
        QueueRedraw();
    }

    // Walk the stack from the most recently placed object to the oldest.
    // Repeated clicks cycle only through items under this point.
    int PropAtPointer()
    {
        if(track.Props==null) return -1;
        V p=Ground(pointer);
        int first=-1;
        bool passed=false;
        for(int i=track.Props.Count-1;i>=0;i--)
        {
            var prop=track.Props[i];
            var d=p-new V(prop.X,prop.Y);
            var (width,length)=PropPlacement.Size(prop);
            var axis=PropPlacement.Forward(prop.Angle);
            float x=2*(d.Y*axis.X-d.X*axis.Y)/width,y=2*V.Dot(d,axis)/length;
            if(d.LengthSquared()*zoom*zoom>121)
            {
                if(Math.Abs(x)>1 || Math.Abs(y)>1) continue;
                if(PropPlacement.IsWater(prop.Kind) && x*x+y*y>
                    PropPlacement.Shore(prop,MathF.Atan2(y,x)).LengthSquared()) continue;
            }
            if(first<0) first=i;
            if(passed) return i;
            passed=i==propIndex;
        }
        return first;
    }

    TrackProp? PropPreview()
    {
        if(draftProp!=null) return draftProp;
        var point=SceneryPoint(Ground(pointer),grid || !isolated && Input.IsKeyPressed(Key.Shift));
        if(movingProp && SelectedProp is {} placed) return placed with {X=point.X,Y=point.Y,Angle=brushAngle};
        return propBrush is {} kind?new TrackProp(kind,point.X,point.Y,brushAngle):null;
    }

    bool PropOverlap(TrackProp prop)=>!PropPlacement.Fits(prop,world.Clearance,layout) ||
        !PropPlacement.ClearOfObjects(prop,track,propIndex);

    void StoreProp(TrackProp next)
    {
        string group=PropPlacement.IsWater(next.Kind)?"Water":"Scenery";
        if(!next.Valid())
        {
            string reason="Use 2–512 m dimensions and stay within 100 km of the origin";
            LogDesign($"{group} edit rejected · {next.Kind} · reason={reason}");
            Notify(reason);
            return;
        }
        var (w,l)=PropPlacement.Size(next);
        if(SelectedProp is {} old)
        {
            if(old!=next)
            {
                Change(()=>track.Props![propIndex]=next);
                LogDesign($"{group} edit · updated {next.Kind} · size={Number(w)}x{Number(l)}m angle={Number(next.Angle)}°");
            }
        }
        else
        {
            if(track.Props?.Count>=PropPlacement.Limit)
            {
                LogDesign($"{group} edit rejected · {next.Kind} · reason=object limit reached");
                Notify("Object limit reached");
                return;
            }
            Change(()=>(track.Props??=[]).Add(next));
            propIndex=track.Props!.Count-1;
            LogDesign($"{group} edit · added {next.Kind} · size={Number(w)}x{Number(l)}m angle={Number(next.Angle)}°");
        }
        propBrush=null;
        movingProp=false;
        brushAngle=next.Angle;
        QueueRedraw();
    }

    void PropClick()
    {
        if(riverTool) { RiverClick(); return; }
        if(PropPreview() is {} next) StoreProp(next);
        else PickProp(null,PropAtPointer());
    }

    void RotateProp(int degrees)
    {
        var current=SelectedProp;
        brushAngle=(brushAngle+degrees+360)%360;
        if(!movingProp && current is {} placed) StoreProp(placed with {Angle=brushAngle});
        QueueRedraw();
    }

    void MoveProp()
    {
        if(SelectedProp is not {} p) return;
        movingProp=!movingProp;
        brushAngle=p.Angle;
        toolCursor=Project(new(p.X,p.Y));
        ReturnToMap();
    }

    void DeleteProp()
    {
        if(SelectedProp is not {} removed) return;
        string group=PropPlacement.IsWater(removed.Kind)?"Water":"Scenery";
        Change(()=>track.Props!.RemoveAt(propIndex));
        LogDesign($"{group} edit · deleted {removed.Kind}");
        PickProp(null);
    }

    TrackProp Sized(TrackProp p,bool width,float value)
    {
        var (w,h)=PropPlacement.Size(p);
        if(aspectLock)
        {
            float scale=value/(width?w:h);
            return p with {Width=w*scale,Length=h*scale};
        }
        return width?p with {Width=value}:p with {Length=value};
    }

    void StepSize(bool width,int delta)
    {
        if(SelectedProp is not {} p) return;
        var (w,h)=PropPlacement.Size(p);
        StoreProp(Sized(p,width,(width?w:h)+delta));
    }

    Vector2 HandleAt(TrackProp p,PropGrip g)
    {
        var (width,length)=PropPlacement.Size(p);
        var forward=Screen(PropPlacement.Forward(p.Angle));
        var across=new Vector2(-forward.Y,forward.X);
        var centre=Project(new(p.X,p.Y));
        return g switch {
            PropGrip.Width=>centre+across*Math.Max(31,width*zoom*.5f),
            PropGrip.Length=>centre+forward*Math.Max(31,length*zoom*.5f),
            PropGrip.Rotate=>centre-forward*Math.Max(36,length*zoom*.5f+19),
            _=>centre
        };
    }

    void PropPress()
    {
        _=SelectedProp;
        if(riverTool) { RiverPress(); return; }
        if(SelectedProp is {} p && !movingProp)
        {
            foreach(var axis in new[]{PropGrip.Width,PropGrip.Length,PropGrip.Rotate,PropGrip.Move})
                if(HandleAt(p,axis).DistanceTo(pointer)<=12)
                {
                    grip=axis;
                    gripStart=pointer;
                    draftProp=p;
                    drag=Drag.Prop;
                    return;
                }
        }
        PropClick();
    }

    void DragProp(bool snap)
    {
        if(SelectedProp is not {} p) return;
        var delta=Data(pointer-gripStart)/zoom;
        if(grip==PropGrip.Move)
        {
            var point=SceneryPoint(new V(p.X,p.Y)+delta,grid || snap);
            draftProp=p with {X=point.X,Y=point.Y};
        }
        else if(grip==PropGrip.Rotate)
        {
            var c=Project(new(p.X,p.Y));
            float angle=p.Angle-Mathf.RadToDeg((gripStart-c).AngleTo(pointer-c));
            if(snap) angle=MathF.Round(angle/15)*15;
            draftProp=p with {Angle=Mathf.PosMod(angle,360)};
        }
        else
        {
            var (w,h)=PropPlacement.Size(p);
            var f=PropPlacement.Forward(p.Angle);
            bool width=grip==PropGrip.Width;
            float size=width?w+2*(delta.Y*f.X-delta.X*f.Y):h+2*V.Dot(delta,f);
            draftProp=Sized(p,width,MathF.Round(size,snap?0:1));
        }
    }

    void FinishProp(bool cancel)
    {
        var next=draftProp;
        draftProp=null;
        if(cancel || !Canvas.HasPoint(pointer) || next==null) return;
        if(pointer.DistanceTo(gripStart)<3)
        {
            if(grip==PropGrip.Move) PickProp(null,PropAtPointer());
            return;
        }
        StoreProp(next.Value);
    }

    void CancelScenery()
    {
        if(riverTool) { CancelRiver(); return; }
        if(movingProp) MoveProp();
        else if(propBrush!=null || SelectedProp!=null) PickProp(null);
        else SetMode(Mode.Edit);
    }

    bool PropKey(Key key)
    {
        _=SelectedProp;
        if(riverTool && RiverKey(key)) return true;
        switch(key)
        {
            case Key.O: OpenObjectTools(); break;
            case Key.Left: case Key.Right: case Key.Up: case Key.Down:
                if(!Canvas.HasPoint(pointer)) pointer=MapCentre;
                Vector2 dir=key switch {Key.Left=>Vector2.Left,Key.Right=>Vector2.Right,Key.Up=>Vector2.Up,_=>Vector2.Down};
                var next=pointer+dir*(!isolated && Input.IsKeyPressed(Key.Shift)?1:12);
                var bounded=next.Clamp(Canvas.Position+Vector2.One*20,Canvas.End-Vector2.One*20);
                if(next!=bounded) Pan(bounded-next);
                pointer=bounded; break;
            case Key.Enter: case Key.KpEnter:
                if(!Canvas.HasPoint(pointer)) pointer=MapCentre;
                PropClick(); break;
            case Key.Delete: case Key.Backspace: DeleteProp(); break;
            case Key.M: MoveProp(); break;
            case Key.Q: RotateProp(15); break;
            case Key.R: RotateProp(-15); break;
            case Key.X: PickProp(null,PropAtPointer()); break;
            default: return false;
        }
        QueueRedraw();
        return true;
    }

    bool PropButton(JoyButton b)
    {
        if(drag!=Drag.None) return true;
        if(b==JoyButton.B) { CancelScenery(); return true; }
        if(b==JoyButton.Back) { Undo(); return true; }
        return PropKey(b switch {
            JoyButton.DpadLeft=>Key.Left,JoyButton.DpadRight=>Key.Right,
            JoyButton.DpadUp=>Key.Up,JoyButton.DpadDown=>Key.Down,
            JoyButton.A=>Key.Enter,JoyButton.X=>Key.X,JoyButton.Y=>Key.O,
            JoyButton.LeftShoulder=>Key.Q,JoyButton.RightShoulder=>Key.R,_=>Key.None
        });
    }

    void TreePicker(float x,float y,float width,TrackProp? tree)
    {
        int variant=tree is {} p ? CircuitWorld.PlantedTree(track,p) : -1;
        var style=tree!=null ? CircuitWorld.TreeFamily(variant) : track.WoodlandStyle;
        bool pinned=tree!=null ? tree.Value.TreeVariant!=null : style!=TreeStyle.Auto;
        bool enabled=!movingProp && (tree!=null || track.Land?.Trees!=0);
        string title=tree==null?"Woodland":"Tree style";
        string status=!enabled && tree==null?"None":pinned?$"{style} · Pinned":tree==null?"Auto · Mixed":$"Auto · {style}";
        Label(title,x,y+11,13,Text,bold);
        Label(status,x+width,y+11,13,pinned?High:Dim,bold,1);
        void Set(TreeStyle choice)
        {
            if(tree is {} item)
                StoreProp(item with {TreeVariant=choice==TreeStyle.Auto?null:(byte)CircuitWorld.PlantedTree(track,item,choice)});
            else Change(()=>track.WoodlandStyle=choice);
        }
        float half=(width-8)/2;
        Button(new(x,y+27,half,30),"Next style",
            enabled?()=>Set(style==TreeStyle.Palm?TreeStyle.Broadleaf:style+1):null,
            hint:tree==null?"Choose and pin a style for generated trees":"Choose and pin the next tree style");
        void TogglePin()
        {
            if(pinned) Set(TreeStyle.Auto);
            else if(tree is {} current) StoreProp(current with {TreeVariant=(byte)variant});
        }
        bool pin=tree!=null && !pinned;
        Button(new(x+half+8,y+27,half,30),pin?"Pin":"Auto",
            enabled && (pinned || pin)?TogglePin:null,
            hint:pin?"Keep this tree’s shape and colour when moving it":"Restore automatic tree selection");
    }

    void DrawPropPanel(float x,float y,float width)
    {
        var current=SelectedProp;
        bool tools=dialog==Dialog.ObjectTools;
        float half=(width-8)/2;
        if(riverTool) DrawRiverPanel(x,y,width);
        else if(current is {} p)
        {
            var value=draftProp??p;
            var (w,h)=PropPlacement.Size(value);
            Label(p.Kind.ToString(),x,y+12,16,Text,bold);
            Label($"{propIndex+1} / {track.Props!.Count}",x+width,y+12,13,Dim,bold,1);
            Button(new(x,y+31,half,31),movingProp?"Cancel move":"Move",MoveProp,hint:"Move  ·  M");
            Button(new(x+half+8,y+31,half,31),"Next object",()=>{
                int index=(propIndex+1)%track.Props!.Count;
                PickProp(null,index);
                var other=track.Props[index];
                pointer=Project(new(other.X,other.Y));
                if(!Canvas.HasPoint(pointer)) { centre=new(other.X,other.Y); pointer=MapCentre; UpdateCamera(); }
            },hint:"Cycle through every object");
            Button(new(x,y+70,82,30),"Left 15°",()=>RotateProp(15),hint:"Rotate left  ·  Q");
            Button(new(x+width-82,y+70,82,30),"Right 15°",()=>RotateProp(-15),hint:"Rotate right  ·  R");
            Label(Number((360-(movingProp?brushAngle:value.Angle))%360)+"°",x+width/2,y+85,14,High,bold,.5f);
            void DimRow(bool across,string name,float length,float top)
            {
                Label(name,x,top+15,13,Text,medium);
                Label(Number(length)+" m",x+113,top+15,13,High,bold,1);
                int i=0;
                foreach(int n in new[]{-10,-1,1,10})
                {
                    string label=n>0?"+"+n:n.ToString();
                    Button(new(x+width-130+i++*33,top,31,30),label,movingProp?null:()=>StepSize(across,n),
                        hint:name+" "+label+" m");
                }
            }
            DimRow(true,"Width",w,y+108);
            DimRow(false,"Length",h,y+145);
            Button(new(x,y+184,half,30),aspectLock?"Ratio locked":"Lock ratio",()=>aspectLock=!aspectLock,primary:aspectLock);
            Button(new(x+half+8,y+184,half,30),"Reset size",movingProp?null:()=>StoreProp(p with{Width=null,Length=null}));
            Button(new(x,y+222,half,30),"Add object",()=>{
                PickProp(null);
                if(tools) OpenObjectTools();
            });
            Button(new(x+half+8,y+222,half,30),"Delete",DeleteProp,hint:"Remove object  ·  Delete");
            if(p.Kind==PropKind.Tree)
            {
                TreePicker(x,y+260,width,p);
                y+=65;
            }
            else if(PropPlacement.IsWater(p.Kind))
            {
                Label("Shoreline shape",x,y+262,13,Text,bold);
                int si=(int)p.Shape;
                Choice(new(x,y+278,width,30),["Classic","Round","Crescent","Bay"],si<4?si:-1,
                    s=>StoreProp(p with {Shape=(WaterShape)s}));
                Choice(new(x,y+312,width,30),["Long","Twin","Elbow"],si>=4?si-4:-1,
                    s=>StoreProp(p with {Shape=(WaterShape)(s+4)}));
                y+=90;
            }
            bool clash=value.Valid() && PropOverlap(value);
            Label(!value.Valid()?"Size limit · 2 to 512 m":movingProp?"Choose the new centre":clash?"Overlap · placement allowed":"Drag centre, W, L or turn handle",
                x,y+272,13,clash || !value.Valid()?Warning:Text,bold,limit:width);
        }
        else
        {
            Label("OBJECTS",x,y+11,12,Dim,bold);
            Label($"{track.Props?.Count??0} / {PropPlacement.Limit}",x+width,y+11,13,Text,bold,1);
            for(int i=0;i<=PropKinds.Length;i++)
            {
                PropKind? kind=i<PropKinds.Length?PropKinds[i]:null;
                var area=new Rect2(x+i%2*(half+8),y+27+i/2*38,half,32);
                Button(area,kind?.ToString()??"Select",()=>PickProp(kind),primary:propBrush==kind,
                    hint:kind==null?"Select object":"Place "+kind,padDefault:kind==propBrush);
            }
            Button(new(x,y+179,width,34),"River",NewRiver,hint:"Draw or edit rivers");
            TreePicker(x,y+221,width,null);
            y+=65;
            Label(propBrush==null?"Click again to reach lower layers":"Click the map to place",x,y+232,14,Text,bold,limit:width);
            Label("Orange · overlap allowed",x,y+255,13,Warning,medium,limit:width);
            Label("Roads and pits stay clear.",x,y+274,13,Dim,medium,limit:width);
        }
        string controls=tools
            ? usingPad?"D-pad   Choose     A   Apply     B   Back":"Arrows   Choose   Enter   Apply   Esc   Back"
            : usingPad?"D-pad   Move     A   Place     Y   Tools":"Arrows   Move   Enter   Place   O   Tools";
        Label(controls,
            x,y+296,12,Dim,medium,limit:width);
        Button(new(x,y+315,58,34),"Undo",history.CanUndo || riverDraft.Count>0?()=>Undo():null);
        Button(new(x+64,y+315,58,34),"Redo",history.CanRedo || riverRedo.Count>0?()=>Undo(true):null);
        Button(new(x+128,y+315,width-128,34),tools?"Back to map":"Done",()=>{
            if(tools) ReturnToMap();
            else if(riverDraft.Count==0 || SaveRiver()) SetMode(Mode.Edit);
        });
    }

    void DrawPropMarkers()
    {
        _=SelectedProp;
        bool onMap=Canvas.HasPoint(pointer) && dialog==Dialog.None && drag==Drag.None && Hit(pointer)==null;
        DrawRivers(onMap);
        int hovered=onMap && !movingProp && propBrush==null && !riverTool?PropAtPointer():-1;
        if(track.Props is {} placed)
            for(int i=0;i<placed.Count;i++)
                if(i!=propIndex) Marker(placed[i],i==hovered,true);
        if(SelectedProp is {} current && draftProp==null && !(onMap && movingProp))
            Marker(current,true,!PropOverlap(current));
        if((onMap || draftProp!=null) && PropPreview() is {} preview && preview.Valid())
        {
            bool clash=PropOverlap(preview);
            Marker(preview,true,!clash);
            if(clash)
            {
                var point=Project(new(preview.X,preview.Y))+new Vector2(18,16);
                Box(new(point,new Vector2(155,26)),Ink,5);
                Label("Overlap allowed",point.X+10,point.Y+13,13,Warning,bold);
            }
        }
        if(!movingProp && (draftProp??SelectedProp) is {} p && p.Valid())
        {
            var centre=HandleAt(p,PropGrip.Move);
            foreach(var axis in new[]{PropGrip.Width,PropGrip.Length,PropGrip.Rotate})
            {
                var handle=HandleAt(p,axis);
                DrawLine(centre,handle,new Color(Text,.68f),1,true);
                Dot(handle,11,High);
                Dot(handle,9,Ink);
                Label(axis==PropGrip.Width?"W":axis==PropGrip.Length?"L":"R",handle.X,handle.Y,11,Text,bold,.5f);
            }
        }
        if(onMap && drag==Drag.None)
        {
            DrawCircle(pointer,7,White,false,1.5f,true);
            DrawLine(pointer-Vector2.Right*12,pointer+Vector2.Right*12,White,1);
            DrawLine(pointer-Vector2.Down*12,pointer+Vector2.Down*12,White,1);
        }

        void Marker(TrackProp prop,bool active,bool valid)
        {
            Vector2 p = Project(new V(prop.X,prop.Y));
            var (width,depth) = PropPlacement.Size(prop);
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
                    var shore=PropPlacement.Shore(prop,i*MathF.Tau/segments);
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
