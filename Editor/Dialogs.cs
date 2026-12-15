using Godot;
using System;

namespace TrackLab;
public partial class Studio
{
    void DrawDialog()
    {
        Box(new Rect2(Vector2.Zero,Size),new Color("080b11b5"));
        Register(new Rect2(Vector2.Zero,Size),()=>Open(Dialog.None));
        if (dialog==Dialog.Themes) { ThemePicker(); return; }
        if (dialog==Dialog.Setup) { SessionSetup(); return; }
        var size=dialog switch { Dialog.Save=>new Vector2(462,252), Dialog.Library=>new(740,662), _=>new(565,544) };
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,15);
        Box(body,Panel,15);
        float x=body.Position.X+28,y=body.Position.Y,r=body.End.X-28;
        Label(dialog switch {Dialog.Save=>"Save circuit",Dialog.Library=>"Circuit library",_=>"Editor controls"},
           x,y+41,23,Text,bold);
        IconButton(new(r-28,y+23,36,36),"close",()=>Open(Dialog.None),"Close  ·  Esc");
        if (dialog==Dialog.Save)
        {
            Label("Circuit name",x,y+88,14,Dim,bold);
            nameBox.Position=new Vector2(x,y+105);
            nameBox.Size=new Vector2(r-x,44);
            bool confirm=confirmName.Length>0;
            if (confirm) Label("This replaces the circuit with the same name.",x,y+168,13,Warning);
            Button(new(r-232,y+188,100,40),"Cancel",()=>Open(Dialog.None),bare:true);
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
                row+=29;
            }
            Help("V   /   Drag","Select or move a control point");
            Help("D   /   Click","Draw a new circuit or insert a point");
            Help("Enter","Join the last point to the first");
            Help("Delete","Remove the selected point");
            Help("K   /   Click an edge","Set kerbs on the nearest corner");
            Help("E   /   Drag a dot","Change height on the elevation profile");
            Help("P   /   Click a straight","Place the pit lane and starting grid");
            Help("Shift   /   G","Snap to 10 m while dragging or toggle grid");
            Help("F   /   B   /   I","Fit circuit, racing line or hide handles");
            Help("Tab   /   L   /   F5","Switch view, preview a lap or drive");
            Help("Ctrl / Cmd + Z","Undo an edit, add Shift to redo");
            Help("Ctrl / Cmd + S / O","Save to library or open a circuit");
            Help("Esc","Cancel a drag or return to selection");
            Help("F8   /   Shift + F8","Mark a moment or show the playtest log");
            Label("Audio by vinish.dev  ·  CC BY 4.0  ·  pitched and layered in game",x,y+500,13,Dim);
            Label("vinish.dev/free-sound-effects    /    Trackside models by Kenney",x,y+519,13,Dim);
            return;
        }
        Label("EXAMPLE CIRCUITS",x,y+91,12,Dim,bold);
        for (int i=0;i<examples.Length;i++)
        {
            Circuit c=examples[i];
            Layout l=miniatures[c.Name];
            Rect2 card=new(x+(i%3)*232,y+114+(i/3)*162,220,150);
            Box(card,Hot(card)?Hover:Ink,10);
            MiniMap(l,new Rect2(card.Position+new Vector2(32,15),new(156,69)));
            Label(c.Name,card.Position.X+17,card.Position.Y+105,16,Text,bold);
            Label(Number(l.Length/1000,"0.000")+" km   ·   "+l.Corners+" turns",card.Position.X+17,card.Position.Y+130,13,Dim);
            Register(card,()=>Switch(c.Copy()));
        }
        y+=126;
        Label("SAVED CIRCUITS",x,y+327,12,Dim,bold);
        int pages=(saved.Length+2)/3;
        if (pages>1)
        {
            Label($"{page+1} / {pages}",r-91,y+327,13,Dim,bold,1);
            IconButton(new(r-72,y+311,32,32),"back",page>0?()=>page--:null,"Previous page");
            IconButton(new(r-32,y+311,32,32),"next",page+1<pages?()=>page++:null,"Next page");
        }
        for (int i=0;i<3 && page*3+i<saved.Length;i++)
        {
            string entry=saved[page*3+i];
            Rect2 line=new(x,y+350+i*54,r-x,48);
            Box(line,Hot(line)?Hover:Ink,7);
            Icon("flag",line.Position+new Vector2(24,24),Dim,18);
            Label(entry,x+48,line.GetCenter().Y,15,Text,bold,0,r-x-100);
            Icon("next",new(r-24,line.GetCenter().Y),Dim,16);
            Register(line,()=>
            {
                if (store.Load(entry) is Circuit c) Switch(c);
                else Notify("That circuit could not be opened");
            });
        }
        if (saved.Length==0)
        {
            Box(new Rect2(x,y+350,r-x,156),Ink,10);
            Icon("save",new(Size.X/2,y+396),Dim,24);
            Label("Your library is empty",Size.X/2,y+432,16,Text,bold,.5f);
            Label("Use Save to keep a named copy of a circuit.",Size.X/2,y+461,14,Dim,null,.5f);
        }
    }
}
