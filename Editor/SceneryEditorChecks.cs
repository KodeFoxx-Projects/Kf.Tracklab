using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using V=System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    async Task VerifySceneryEditor(Func<Task> frame,Func<string,Task> capture)
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Scenery editor · "+detail);
        }
        Check(isolated,"requires a private profile");
        SetProcessInput(false);
        void KeyDown(Key key,bool control=false)
        {
            using var e=new InputEventKey{Keycode=key,Pressed=true,CtrlPressed=control};
            _Input(e);
        }
        void Pad(JoyButton key)
        {
            selectedPad=3;
            using var e=new InputEventJoypadButton {Device=3,ButtonIndex=key,Pressed=true};
            Check(HandlePad(e),"controller "+key);
        }
        void Press(Vector2 p,bool down)
        {
            using var e=new InputEventMouseButton{Position=p,ButtonIndex=MouseButton.Left,Pressed=down};
            _Input(e);
            _GuiInput(e);
        }
        void Click(Vector2 p) { Press(p,true); Press(p,false); }
        void Move(Vector2 p)
        {
            using var e=new InputEventMouseMotion{Position=p,Relative=p-pointer};
            _Input(e); _GuiInput(e);
        }
        Rect2 Control(string hint)
        {
            var t=targets.Find(t=>t.Hint==hint && t.Click!=null);
            Check(t.Click!=null && Hit(t.Area.GetCenter())?.Area==t.Area,"missing or obscured "+hint);
            return t.Area;
        }
        void TabTo(Rect2 area)
        {
            for(int i=0;i<=targets.Count;i++)
            {
                if(keyboardFocus && padArea==area) return;
                KeyDown(Key.Tab);
            }
            throw new InvalidOperationException("Unreachable scenery control");
        }
        Switch(examples[0].Copy());
        track.Name="Silver Narrows";
        track.Props=null;
        track.Rivers=null;
        grid=false;
        var road=layout.Road[0].Position;
        centre=road;
        zoom=1.7f;
        UpdateCamera();
        pointer=MapCentre;
        await frame();
        KeyDown(Key.O); await frame();
        Check(dialog==Dialog.ObjectTools,"open object tools");
        TabTo(Control("Place Tree"));
        await capture("Designer-ObjectTools");
        Pad(JoyButton.A); await frame();
        Check(dialog==Dialog.None && propBrush==PropKind.Tree,"pad chooses object");
        KeyDown(Key.Enter); await frame();
        Check(track.Props?.Count==1 && SelectedProp is {Kind:PropKind.Tree} tree &&
            world.VisibleProp(tree) && PropOverlap(tree),"tree on road retained");
        foreach(var kind in new[]{PropKind.Grandstand,PropKind.Pond,PropKind.Lake})
        {
            PickProp(kind);
            Move(MapCentre);
            await frame();
            Check(PropPreview()?.Kind==kind,"overlap preview "+kind);
            Click(MapCentre); await frame();
            Check(SelectedProp is {} placed && world.VisibleProp(placed),"overlap retained "+kind);
        }
        Check(track.Props!.Count==4,"overlapping stack");
        Click(MapCentre); await frame();
        Check(SelectedProp?.Kind==PropKind.Pond,"select buried pond");
        Pad(JoyButton.X);
        Check(SelectedProp?.Kind==PropKind.Grandstand,"cycle to stand");
        Pad(JoyButton.LeftShoulder);
        var original=SelectedProp!.Value;
        Check(original.Angle==15,"rotation through neighbours");
        var handle=HandleAt(original,PropGrip.Width);
        var delta=new Vector2(30,-8);
        Press(handle,true); Move(handle+delta);
        Check(draftProp?.Width>52 && SelectedProp==original,"drag preview before commit");
        await capture("Designer-LocalAxes");
        KeyDown(Key.Escape);
        Check(SelectedProp==original && draftProp==null,"cancel resize");
        Press(handle,true); Move(handle+delta); Press(handle+delta,false);
        var wider=SelectedProp!.Value;
        Check(wider.Width>52 && wider.Length==null && wider.X==original.X && wider.Y==original.Y,"local width");
        KeyDown(Key.Z,true); Check(track.Props![1]==original,"one undo per drag");
        KeyDown(Key.Y,true); Check(track.Props![1]==wider,"redo resize");
        PickProp(null,1);
        aspectLock=true;
        Pad(JoyButton.Y); await frame();
        TabTo(Control("Length +10 m")); KeyDown(Key.Enter); await frame();
        var scaled=SelectedProp!.Value;
        Check(scaled.Length==34 && Math.Abs(scaled.Width!.Value/34-wider.Width!.Value/24)<.001f,"locked dimensions");
        Pad(JoyButton.B);
        aspectLock=false;
        KeyDown(Key.M); Move(MapCentre+new Vector2(42,-30));
        KeyDown(Key.Enter); await frame();
        var moved=SelectedProp!.Value;
        Check(moved.Width==scaled.Width && moved.Length==scaled.Length && moved.X!=scaled.X &&
            track.Props![0].X==original.X,"move resizes neither footprint nor neighbour");
        StepSize(true,600);
        Check(SelectedProp==moved && toastTime>0 && toast.Contains("512"),"explain excessive width");
        toastTime=0;
        PickProp(null,2);
        StoreProp(SelectedProp!.Value with{Width=7,Length=109,Angle=85});
        PickProp(null,3);
        StoreProp(SelectedProp!.Value with{Width=128,Length=63,Angle=22});
        var lake=SelectedProp!.Value;
        var spin=HandleAt(lake,PropGrip.Rotate);
        Press(spin,true);
        var turned=MapCentre+(spin-MapCentre).Rotated(.4f);
        Move(turned); Press(turned,false);
        Check(SelectedProp is {} rotated && rotated.Angle!=lake.Angle && rotated.X==lake.X && rotated.Y==lake.Y,
            "centred rotation handle");
        PickProp(null);
        await frame();
        Click(Control("Draw or edit rivers").GetCenter());
        var a=MapCentre+new Vector2(-190,-95);
        Press(a,true);
        for(int i=1;i<=16;i++) Move(a+new Vector2(i*22,i*10+MathF.Sin(i*.73f)*81));
        Press(pointer,false);
        Check(riverDraft.Count==17 && track.Rivers==null,"freehand draft");
        KeyDown(Key.Z,true);
        Check(riverDraft.Count==0 && track.Props!.Count==4,"undo one stroke");
        KeyDown(Key.Y,true);
        Check(riverDraft.Count==17,"redo stroke");
        Pad(JoyButton.RightShoulder); Pad(JoyButton.DpadRight); Pad(JoyButton.A);
        Check(riverDraft.Count==18 && riverDraft[^1].Width==16,"pad point and width");
        await capture("Designer-RiverBrush");
        Pad(JoyButton.X); await frame();
        Check(track.Rivers is [{Count:18}] && River!=null,"finish river");
        var old=River![5];
        var point=Project(old.Position);
        Press(point,true); Move(point+Vector2.Down*23); Press(pointer,false);
        Check(River![5].Y!=old.Y,"move a bank point");
        KeyDown(Key.R);
        Check(River![5].Width==old.Width+2,"edit a bank width");
        KeyDown(Key.Delete);
        Check(River!.Count==17,"erase one point");
        Undo(); Check(track.Rivers![0].Count==18,"undo deletion");
        Undo(true); Check(track.Rivers![0].Count==17,"redo deletion");
        NewRiver(); Click(a); Click(a+Vector2.Up*60); KeyDown(Key.Escape);
        Check(riverDraft.Count==0 && track.Rivers!.Count==1,"discard unfinished stroke");
        SelectPoint(0,5);
        await capture("Designer-RiverPoint");
        using(var pan=new InputEventPanGesture {Position=MapCentre,Delta=Vector2.Right})
            _GuiInput(pan);
        float initialZoom=zoom;
        using(var pinch=new InputEventMagnifyGesture {Position=MapCentre,Factor=1.2f})
            _GuiInput(pinch);
        Check(centre!=road && zoom>initialZoom && River!.Count==17,"trackpad pan and magnification");
        var pit=layout.Pit[layout.Pit.Length/2];
        centre=pit.Position;
        UpdateCamera();
        NewRiver();
        var across=SurfaceMap.Right(pit.Tangent)*26;
        pointer=Project(pit.Position+across); KeyDown(Key.Enter);
        pointer=Project(pit.Position-across); KeyDown(Key.Enter);
        KeyDown(Key.X);
        KeyDown(Key.Delete);
        Check(River?.Count==2 && track.Rivers?.Count==2,"minimum point count protects pit crossing");
        EraseRiver(true);
        Check(track.Rivers!.Count==1,"explicit river erase");
        PickProp(PropKind.Tree);
        pointer=MapCentre;
        KeyDown(Key.Enter);
        Check(SelectedProp is {} atPit && world.VisibleProp(atPit) && PropOverlap(atPit),"pit marker retained");
        store.Save(track);
        var export=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(configPath)!,"silver.tracklab");
        ProjectStore.ExportCircuit(track,export);
        foreach(var copy in new[]{track.Copy(),store.Load(track.Name)!,ProjectStore.PreviewImport(export)})
        {
            Check(copy.Props!.SequenceEqual(track.Props!) && copy.Rivers!.Single().SequenceEqual(track.Rivers!.Single()),
                "independent copy, reopen and exchange");
            copy.Rivers![0].Clear();
            Check(track.Rivers![0].Count==17,"no shared river points");
        }
        var keep=track.Props!.ToArray();
        Change(()=>{for(int i=0;i<track.Points.Count;i++) track.Points[i]=track.Points[i] with{X=track.Points[i].X+340};});
        Check(keep.SequenceEqual(track.Props!) && keep.All(world.VisibleProp),"road move retains scenery");
        GD.Print("Scenery editor passed · overlapping markers, handles, locked sizing, rivers, undo, copy, reopen and exchange");
    }
}
