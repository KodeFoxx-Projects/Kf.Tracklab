using Godot;
using System;
using System.IO;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    ReferenceMaps referenceMaps=null!;
    ReferenceMap mapState,mapBefore;
    ImageTexture? mapTexture;
    byte[]? mapImage;
    string? mapVenue;
    bool mapVisible;
    V? mapAnchor;

    ulong pendingMapSave;

    void LogMapAdjusted() => LogDesign(
        $"Map reference · adjusted opacity={Number(mapState.Opacity*100,"0")}% rot={Number(mapState.Rotation)}° scale={Number(mapState.MetresPerPixel,"0.###")}m/px");

    void FlushMapChange()
    {
        if(pendingMapSave==0) return;
        pendingMapSave=0;
        if(mapVenue!=null && mapImage!=null)
        {
            WriteReference(mapVenue);
            LogMapAdjusted();
        }
    }

    void ClearReference()
    {
        FlushMapChange();
        mapVisible=false;
        mapTexture?.Dispose();
        mapTexture=null;
        mapImage=null;
        mapVenue=null;
        mapAnchor=null;
        if(mode==Mode.Calibrate) SetMode(Mode.Align);
    }

    bool NamedMap => HasVenueName(track);

    void PersistReference()
    {
        if(mapImage==null || !NamedMap) return;
        pendingMapSave=0;
        WriteReference(ProjectStore.VenueKey(track));
    }

    void WriteReference(string key)
    {
        if(mapImage==null) return;
        try
        {
            referenceMaps.Save(key,mapState,mapImage);
            mapVenue=key;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { Notify("Map is available for this edit only. Check local storage."); }
    }

    void ForgetReference()
    {
        var before=track;
        var confirm=new ConfirmationDialog { Title="Forget this map?",OkButtonText="Forget map",
            DialogText="Remove the local copy for all layouts here?\nThe original image and the circuits will be kept." };
        AddChild(confirm);
        confirm.Confirmed+=()=>
        {
            if(before!=track) return;
            try
            {
                pendingMapSave=0;
                if(mapVenue!=null) referenceMaps.Forget(mapVenue);
                else if(mapImage==null && NamedMap) referenceMaps.Forget(ProjectStore.VenueKey(track));
                ClearReference();
                LogDesign("Map reference · forgotten");
                QueueRedraw();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            { Notify("Could not remove the local map. Check storage permissions."); }
        };
        confirm.VisibilityChanged+=()=>{ if(!confirm.Visible) confirm.QueueFree(); };
        confirm.PopupCentered();
    }

    void PickReference()
    {
        var current=track;
        var picker=new FileDialog
        {
            Access=FileDialog.AccessEnum.Filesystem,FileMode=FileDialog.FileModeEnum.OpenFile,
            Title="Choose a local map you have permission to use",
            Filters=["*.png,*.jpg,*.jpeg ; Map image"],UseNativeDialog=true
        };
        AddChild(picker);
        picker.Canceled+=picker.QueueFree;
        picker.FileSelected+=path=>
        {
            picker.QueueFree();
            if(closing || track!=current || mode!=Mode.Align || !Plan) return;
            LoadReference(path);
        };
        picker.PopupCenteredClamped(new Vector2I(740,480));
    }

    void LoadReference(string? path=null)
    {
        try
        {
            ReferenceMap state=default;
            byte[] data;
            if(path==null) (state,data)=referenceMaps.Read(ProjectStore.VenueKey(track));
            else
            {
                using var file=File.OpenRead(path);
                if(file.Length is <=0 or >ReferenceMaps.Limit) throw new InvalidDataException();
                data=new byte[(int)file.Length];
                file.ReadExactly(data);
            }
            bool png=ReferenceMaps.CheckDimensions(data);
            using var image=new Image();
            if((png?image.LoadPngFromBuffer(data):image.LoadJpgFromBuffer(data))!=Error.Ok)
                throw new InvalidDataException();
            if(path!=null)
            {
                float scale=Math.Min((MapWidth-132)/image.GetWidth(),(Canvas.Size.Y-80)/image.GetHeight())/zoom;
                state=new(centre.X,centre.Y,Math.Clamp(scale,.01f,100),0,.55f);
            }
            var texture=ImageTexture.CreateFromImage(image);
            ClearReference();
            mapTexture=texture;
            mapImage=data;
            mapState=state;
            mapVisible=true;
            if(path!=null) PersistReference();
            else mapVenue=ProjectStore.VenueKey(track);
            LogDesign($"Map reference · loaded size={image.GetWidth()}x{image.GetHeight()} source={(path==null?"saved":"file")} scale={Number(state.MetresPerPixel,"0.###")}m/px");
            SetMode(Mode.Align);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            LogDesign($"Map reference rejected · load failed · source={(path==null?"saved":"file")}");
            Notify("Use a PNG or JPEG up to 32 MiB and 4096 × 4096 pixels");
        }
    }

    void DrawReference()
    {
        if(!mapVisible || mapTexture==null) return;
        DrawSetTransform(Project(mapState.Centre),Mathf.DegToRad(mapState.Rotation),Vector2.One*(mapState.MetresPerPixel*zoom));
        DrawTexture(mapTexture,-mapTexture.GetSize()/2,new Color(1,1,1,mapState.Opacity));
        DrawSetTransform(Vector2.Zero);
        if(mode==Mode.Calibrate && mapAnchor is V a)
        {
            DrawLine(Project(a),pointer,High,2,true);
            Dot(Project(a),5,High);
            Dot(pointer,5,High);
        }
    }

    void MoveReference(V offset)
    {
        var next=mapState with { X=mapState.X+offset.X,Y=mapState.Y+offset.Y };
        if(next.Valid) mapState=next;
    }

    void AdjustReference(float angle=0,float opacity=0,float scale=1)
    {
        mapState=mapState with { Rotation=(mapState.Rotation+angle)%360,
            Opacity=Math.Clamp(mapState.Opacity+opacity,.1f,1),
            MetresPerPixel=Math.Clamp(mapState.MetresPerPixel*scale,.01f,100) };
        mapVisible=true;
        // A series of rotation clicks should cause just one atomic write.
        if(mapVenue!=null) pendingMapSave=Time.GetTicksMsec()+450;
        else { PersistReference(); if(mapVenue!=null) LogMapAdjusted(); }
        QueueRedraw();
    }

    void MeasureReference()
    {
        V b=Ground(pointer);
        if(mapAnchor is not V a) { mapAnchor=b; return; }
        if((a-b).Length()*zoom<5)
        {
            LogDesign("Map reference rejected · calibrate · reason=points too close");
            Notify("Choose two points farther apart");
            return;
        }
        SetMode(Mode.Align);
        var prompt=new ConfirmationDialog { Title="Calibrate map",DialogText="Known distance between the two points in metres",OkButtonText="Apply scale" };
        var distance=new SpinBox { MinValue=.1,MaxValue=100000,Step=.1,Value=100 };
        prompt.AddChild(distance);
        AddChild(prompt);
        prompt.Confirmed+=()=>
        {
            distance.Apply();
            try
            {
                mapState=mapState.Calibrate(a,b,(float)distance.Value);
                PersistReference();
                LogDesign($"Map reference · calibrated scale={Number(mapState.MetresPerPixel,"0.###")}m/px dist={Number((float)distance.Value,"0.#")}m");
            }
            catch(ArgumentOutOfRangeException)
            {
                LogDesign("Map reference rejected · calibrate · reason=scale out of range");
                Notify("Scale out of range. Try a longer reference distance.");
            }
            QueueRedraw();
        };
        prompt.VisibilityChanged+=()=>{ if(!prompt.Visible) prompt.QueueFree(); };
        prompt.PopupCentered(new Vector2I(430,160));
        distance.GetLineEdit().GrabFocus();
        distance.GetLineEdit().SelectAll();
    }

    void DrawMapPanel(float x,float y,float w)
    {
        float half=(w-8)/2;
        float tab=(w-12)/3;
        Button(new(x,y+14,tab,34),"Map",()=>SetMode(Mode.Align),primary:mode is Mode.Align or Mode.Calibrate);
        Button(new(x+tab+6,y+14,tab,34),"Objects",()=>SetMode(Mode.Props),primary:mode==Mode.Props,hint:"Place trackside objects");
        Button(new(x+2*tab+12,y+14,tab,34),"Land",StartSculpt,primary:mode==Mode.Sculpt,hint:"Sculpt hills or bridge a lake");
        if(mode==Mode.Sculpt) { DrawSculpt(x,y+65,w); return; }
        y+=66;
        if(mode==Mode.Props) { if(dialog!=Dialog.ObjectTools) DrawPropPanel(x,y,w); return; }
        Label("LOCAL REFERENCE",x,y+10,12,High,bold);
        Label("Use an image you may trace.",x,y+34,14,Text);
        Label("Excluded from circuit exports.",x,y+53,13,Dim);
        if(mode==Mode.Calibrate)
        {
            Label(mapAnchor==null?"Click the first point":"Click the second point",x,y+100,16,Text,bold);
            Label("Use a distance you know.",x,y+124,14,Dim);
            Button(new(x,y+152,w,36),"Cancel",()=>SetMode(Mode.Align));
            return;
        }
        bool has=mapTexture!=null;
        Button(new(x,y+74,half,34),has?"Replace…":"Open image…",PickReference);
        Button(new(x+half+8,y+74,half,34),has?(mapVisible?"Hide":"Show"):"Load saved",
            has?()=>{ mapVisible=!mapVisible; QueueRedraw(); }:NamedMap && referenceMaps.Exists(ProjectStore.VenueKey(track))?()=>LoadReference():null);
        if(has)
        {
            void Adjust(int row,string label,Action minus,Action plus)
            {
                var top=y+122+row*38;
                Button(new(x,top,36,32),"−",minus);
                Center(label,new(x+36,top,w-72,32),14,Text,medium);
                Button(new(x+w-36,top,36,32),"+",plus);
            }
            Adjust(0,"Opacity  "+Number(mapState.Opacity*100,"0")+"%",()=>AdjustReference(opacity:-.1f),()=>AdjustReference(opacity:.1f));
            Adjust(1,"Rotate  "+Number(mapState.Rotation)+"°",()=>AdjustReference(-1),()=>AdjustReference(1));
            Adjust(2,Number(mapState.MetresPerPixel,"0.###")+" m/px",()=>AdjustReference(scale:1/1.05f),()=>AdjustReference(scale:1.05f));
            Button(new(x,y+242,w,34),"Set scale from two points",()=>{ mapVisible=true; SetMode(Mode.Calibrate); },hint:"Measure a known distance");
            Label("Drag image   ·   Right-drag view",x,y+296,13,Dim);
            Label(NamedMap?"Shared by layouts on this PC":"Save circuit to keep this map",x,y+316,13,Dim);
        }
        else
        {
            Label("PNG or JPEG   ·   up to 32 MiB",x,y+139,14,Dim);
            Label("1   Align the image",x,y+180,15,Text,bold);
            Label("2   Mark a known distance",x,y+211,15,Text,bold);
            Label("3   Trace the route in plan view",x,y+242,15,Text,bold);
        }
        if(has || NamedMap && referenceMaps.Exists(ProjectStore.VenueKey(track)))
            Button(new(x,y+386,w,30),"Forget map…",ForgetReference,bare:true,hint:"Remove this venue’s local reference");
        Button(new(x,y+341,w,36),has?(track.Closed?"Edit circuit":"Trace route"):"Done",
            ()=>SetMode(track.Closed?Mode.Edit:Mode.Draw),primary:true,hint:"Return to the track with this alignment");
    }
}
