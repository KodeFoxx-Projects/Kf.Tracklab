using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    void DrawDialog()
    {
        menuList=default;
        if(dialog==Dialog.ObjectTools)
        {
            Register(new Rect2(Vector2.Zero,Size),CancelDialog);
            Register(new Rect2(MapWidth,Header,Dock,Size.Y-Header));
            DrawPropPanel(MapWidth+22,Header+66,Dock-44);
            return;
        }
        Box(new Rect2(Vector2.Zero,Size),new Color("080b11b5"));
        Register(new Rect2(Vector2.Zero,Size),CancelDialog);
        if(dialog==Dialog.Landscape) { DrawLandscape(); return; }
        if(dialog==Dialog.FirstDrive) { DrawFirstDrive(); return; }
        if (dialog==Dialog.Telemetry) { HistoryPanel(); return; }
        if (dialog==Dialog.About) { AboutPanel(); return; }
        if (dialog==Dialog.Themes) { ThemePicker(); return; }
        if (dialog==Dialog.KerbPaint) { DrawKerbPaint(); return; }
        if (dialog==Dialog.Barriers) { DrawBarriers(); return; }
        if (dialog==Dialog.Paving) { DrawPaving(); return; }
        if (dialog==Dialog.GhostLibrary) { DrawGhostPicker(); return; }
        if (dialog==Dialog.TestTracks) { DrawTestTracks(); return; }
        if (dialog==Dialog.Layouts) { DrawVenueLayouts(); return; }
        if (dialog==Dialog.Tyres) { TyrePanel(); return; }
        if (dialog is Dialog.StartWeather or Dialog.StartTyres or Dialog.StartReview) { DrawHotlapSetup(); return; }
        if (dialog==Dialog.Setup) { SessionSetup(); return; }
        if (dialog==Dialog.Library && searchDraft!=null) { DrawLibrarySearch(); return; }
        if (dialog==Dialog.Library && (importPreview!=null || revisions!=null)) { DrawExchange(); return; }
        var size=dialog switch { Dialog.Save=>new Vector2(462,252), Dialog.Library=>new(Math.Min(1114,Size.X-10),Math.Min(662,Size.Y-20)), _=>new(565,544) };
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,15);
        Box(body,Panel,15);
        float margin=dialog==Dialog.Library?Math.Clamp((size.X-916)*.5f,14,22):28;
        float x=body.Position.X+margin,y=body.Position.Y,r=body.End.X-margin;
        Label(dialog switch {Dialog.Save=>addingLayout?"Create layout":copySource==null?"Save circuit":"Copy track",Dialog.Library=>choosingHotlap?ModeLabel+"  ·  Choose a circuit":"Circuit library",_=>"Editor controls"},
           x,y+41,23,Text,bold);
        IconButton(new(r-28,y+23,36,36),"close",CancelDialog,"Close  ·  Esc");
        if (dialog==Dialog.Save)
        {
            Label(addingLayout?"Layout name at "+copySource?.VenueName:copySource==null?"Circuit name":"New name for a copy of "+copySource.Name,x,y+88,14,Dim,bold,0,r-x);
            nameBox.Position=new Vector2(x,y+105);
            nameBox.Size=new Vector2(r-x,44);
            bool confirm=confirmName.Length>0;
            Button(new(r-232,y+188,100,40),"Cancel",CancelDialog,bare:true);
            if (copySource!=null)
            {
                Label(confirm?confirmName:addingLayout?"Edit the new route without changing the original.":"The original stays unchanged.",x,y+168,13,confirm?Warning:Dim);
                Button(new(r-120,y+188,120,40),addingLayout?"Create layout":"Copy track",Save,primary:true);
                return;
            }
            if (confirm) Label("This replaces the circuit with the same name.",x,y+168,13,Warning);
            Button(new(x,y+188,118,40),"Copy track",()=>CopyTrack(track),hint:"Copy current track  ·  Ctrl / Cmd + D");
            Button(new(r-120,y+188,120,40),confirm?"Replace":"Save",Save,"save",true);
            return;
        }
        if (dialog==Dialog.Help)
        {
            float row=y+91;
            void Help(string key,string action)
            {
                Label(key,x,row,14,High,bold);
                Label(action,x+178,row,14,Text);
                row+=22;
            }
            Help("V   /   Drag","Select or move a control point");
            Help("D   /   Click","Draw a new circuit or insert a point");
            Help("C   /   Drag sideways","Add a chicane on a straight of 90 m or more");
            Help("Enter","Join the last point to the first");
            Help("Delete","Remove the selected point");
            Help("K   /   Click an edge","Set kerbs on the nearest corner");
            Help("J   /   S","Edit barriers or road surfaces");
            Help("E   /   Drag a dot","Change height on the elevation profile");
            Help("P   /   Click a straight","Place the pit lane and starting grid");
            Help("Shift   /   G","Snap to 10 m while dragging or toggle grid");
            Help("F   /   I","Fit circuit or hide handles");
            Help("B   /   Select a bend","Compare braking and apex speed by car");
            Help("Tab   /   L   /   F5","Switch view, preview a lap or drive");
            Help("Ctrl / Cmd + Z","Undo an edit, add Shift to redo");
            Help("Ctrl / Cmd + S / O","Save to library or open a circuit");
            Help("Ctrl / Cmd + D","Copy the current track under a new name");
            Help("Esc","Cancel a drag or return to selection");
            Help("F8   /   Shift + F8","Mark a moment or show the playtest log");
            Label("Audio by vinish.dev  ·  CC BY 4.0  ·  pitched and layered in game",x,y+500,13,Dim);
            Label("vinish.dev/free-sound-effects    /    Trackside models by Kenney",x,y+519,13,Dim);
            return;
        }
        Button(new(r-483,y+23,108,36),"Autosaves",ViewRevisions,hint:"Recover a previous design as a copy");
        Button(new(r-368,y+23,85,36),"Import",()=>ChooseCircuitFile(false),hint:"Preview a .tracklab file");
        Button(new(r-276,y+23,85,36),"Export",()=>ChooseCircuitFile(true),hint:"Save only the current circuit to a .tracklab file");
        Button(new(r-184,y+23,142,36),"Copy current",()=>CopyTrack(track),
            hint:"Copy the current design, including unsaved edits  ·  Ctrl / Cmd + D");
        DrawLibraryFilters(x,y+72,r);
        if(choosingHotlap && track.Closed)
            Button(new(r-467,y+72,270,34),"Drive current design",()=>{
                EnterStudio();
                Open(Dialog.None);
                PrepareRace();
            },hint:"Drive without reloading  ·  "+track.DisplayTitle);
        Button(new(r-186,y+72,186,34),CanBranch(track)?"Current track layouts":"Save for layouts",
            CanBranch(track)?()=>ShowVenue(track,true):track.Points.Count>0?()=>Open(Dialog.Save):null,
            hint:CanBranch(track)?"Open or add a layout at your current venue":"Name and save this circuit to create alternate layouts");
        float trim=(662-size.Y)*.5f;
        DrawLibraryCircuits(x,y+114,trim,r-x);
        y+=126-2*trim;
        Label("SAVED CIRCUITS",x,y+327,12,Dim,bold);
        menuList=new(x,y+311,r-x,195);
        int pages=(saved.Length+2)/3;
        firstSavedCircuit=default;
        if (pages>1)
        {
            Label(usingPad?"LB / RB   Change page":"PgUp / PgDn   Change page",x+159,y+327,12,Dim);
            Label($"{page+1} / {pages}",r-91,y+327,13,Dim,bold,1);
            IconButton(new(r-72,y+311,32,32),"back",page>0?()=>PageMenu(-1):null,"Previous page");
            IconButton(new(r-32,y+311,32,32),"next",page+1<pages?()=>PageMenu(1):null,"Next page");
        }
        for (int i=0;i<3 && page*3+i<saved.Length;i++)
        {
            string entry=saved[page*3+i];
            Rect2 line=new(x,y+350+i*54,r-x,48);
            if(i==0) firstSavedCircuit=line;
            Box(line,Hot(line)?Hover:Ink,7);
            int index=page*3+i;
            if(index<libraryEntries.Length && libraryEntries[index].Name==entry)
            {
                Circuit savedCircuit=libraryEntries[index];
                if(!libraryPageMaps.TryGetValue(index,out var plan))
                {
                    if(libraryPageMaps.Count>=3) libraryPageMaps.Clear();
                    libraryPageMaps[index]=plan=Geometry.Build(savedCircuit);
                }
                DrawCircuitArt(savedCircuit,plan,new(line.Position+new Vector2(4,3),new(101,42)),Hot(line));
                Label($"{Number(plan.Length/1000,"0.000")} km",r-274,line.GetCenter().Y,13,Dim,medium,1);
            }
            Label(entry,x+120,line.GetCenter().Y,15,Text,bold,0,r-x-484);
            Icon("next",new(r-24,line.GetCenter().Y),Dim,16);
            void LoadEntry(bool copy)
            {
                if (store.Load(entry) is not Circuit c) { Notify("That circuit could not be opened"); return; }
                if (copy) CopyTrack(c);
                else OpenVenueCircuit(c);
            }
            Register(line,()=>LoadEntry(false),choosingHotlap?"Choose saved circuit  ·  "+entry:"",
                i==0 && visibleVenues.Length==0?PadFocus.Initial:PadFocus.Item);
            Button(new(r-254,line.Position.Y+7,93,34),"Layouts",()=>
            {
                if(store.Load(entry) is Circuit c) ShowVenue(c);
                else Notify("That circuit could not be opened");
            },hint:"See or create alternate routes for "+entry);
            Button(new(r-152,line.Position.Y+7,104,34),"Copy track",()=>LoadEntry(true),hint:"Copy the saved version of "+entry);
        }
        if (saved.Length==0)
        {
            Box(new Rect2(x,y+350,r-x,156),Ink,10);
            Icon("save",new(Size.X/2,y+396),Dim,24);
            bool filtered=libraryFiles.Length>0;
            Label(filtered?"No matching saved circuits":"No saved circuits yet",Size.X/2,y+432,16,Text,bold,.5f);
            Label(filtered?"Clear the search to see all your saved circuits.":"Pick a circuit above or choose New circuit to start drawing.",
                Size.X/2,y+461,14,Dim,null,.5f);
        }
    }
}
