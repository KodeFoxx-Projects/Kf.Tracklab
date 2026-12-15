using Godot;
using System;
using System.Threading.Tasks;

namespace TrackLab;

public partial class Studio
{
    // --smoke --workshop uses the disposable profile. Feed the normal input
    // handlers so each frame includes the real layout, inspector and scenery.
    async Task CaptureWorkshop()
    {
        if(!isolated) throw new InvalidOperationException("Workshop capture requires a test profile.");
        var folder=ProjectSettings.GlobalizePath("res://Builds/Workshop");
        System.IO.Directory.CreateDirectory(folder);
        const int knot=8;
        int frame=0;
        muted=true;
        Switch(examples[0].Copy());
        if(!profile) _Input(new InputEventKey{Pressed=true,Keycode=Key.E});
        centre=new(35,52);
        zoom=1.58f;
        UpdateCamera();

        // The OS pointer is outside the framebuffer. Mirror its real input
        // location above the canvas, with a ring while the button is down.
        var cursor=new Control {MouseFilter=MouseFilterEnum.Ignore,Size=Size};
        AddChild(cursor);
        cursor.Draw+=()=>
        {
            if(drag!=Drag.None)
            {
                cursor.DrawCircle(pointer,25,new Color("14141ec0"),false,5,true);
                cursor.DrawCircle(pointer,25,new Color("fff3a7"),false,2.5f,true);
            }
            Vector2[] arrow=[new(0,0),new(2,29),new(9,22),new(15,35),new(21,32),new(15,20),new(25,19),new(0,0)];
            for(int i=0;i<arrow.Length;i++) arrow[i]+=pointer;
            cursor.DrawPolyline(arrow,new Color("0d1119"),4,true);
            cursor.DrawColoredPolygon(arrow[..^1],Colors.White);
        };
        void Move(Vector2 at)=>_GuiInput(new InputEventMouseMotion{Position=at});
        void Press(bool down)=>_GuiInput(new InputEventMouseButton{Position=pointer,ButtonIndex=MouseButton.Left,Pressed=down});
        async Task Capture()
        {
            QueueRedraw();
            cursor.QueueRedraw();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            RenderingServer.ForceDraw(false);
            using var image=GetViewport().GetTexture().GetImage();
            if(image.SavePng($"{folder}/{frame++:D3}.png")!=Error.Ok)
                throw new InvalidOperationException("Could not save workshop frame.");
        }
        async Task Glide(Vector2 end,int count)
        {
            var start=pointer;
            for(int i=1;i<=count;i++)
            {
                Move(start.Lerp(end,Mathf.SmoothStep(0,count,i)));
                await Capture();
            }
        }

        var handle=Project(apex[knot]);
        Move(handle+new Vector2(-85,62));
        await Capture();
        await Glide(handle,5);
        Press(true);
        if(drag!=Drag.Knot || selected!=knot) throw new InvalidOperationException("Corner selection failed.");
        await Glide(handle+new Vector2(181,130),13);
        Press(false);
        await Capture();

        var graph=new Vector2(117+(MapWidth-168)*knotDistance[knot]/layout.Length,
            Size.Y-Footer-98-67*(track.Points[knot].Elevation-graphLow)/(graphHigh-graphLow));
        await Glide(graph,7);
        Press(true);
        if(drag!=Drag.Graph || selected!=knot) throw new InvalidOperationException("Profile selection failed.");
        await Glide(graph-Vector2.Down*(15/metresPerPixel),10);
        Press(false);
        await Capture();
        if(track.Points[knot].Elevation!=27 || layout.Intersects) throw new InvalidOperationException("Unexpected workshop layout.");

        // The real 3D view, orbiting around the apex just edited.
        _Input(new InputEventKey{Pressed=true,Keycode=Key.Tab});
        if(view!=View.Orbit) throw new InvalidOperationException("Could not enter 3D view.");
        orbitCentre=apex[knot];
        orbitScale=3.1f;
        UpdateCamera();
        Move(new(545,449));
        await Capture();
        Press(true);
        if(drag!=Drag.Orbit) throw new InvalidOperationException("Orbit gesture failed.");
        await Glide(new(729,385),18);
        Press(false);
        cursor.Hide();
        for(int i=0;i<3;i++) await Capture();
        cursor.QueueFree();
        GD.Print($"Workshop · {frame} frames · {PointReadout(knot)}");
    }
}
