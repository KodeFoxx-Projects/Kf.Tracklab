using Godot;
using System;
using System.Collections.Generic;

namespace TrackLab;

public partial class Studio
{
    Circuit[] libraryEntries=[];
    readonly Dictionary<int,Layout> libraryPageMaps=new();
    Circuit[]? libraryCircuits;
    readonly List<(Rect2 Card,Rect2 Open)> circuitChoices=[];
    Rect2 firstSavedCircuit;

    // Bumpers step between cards without stopping on Copy or New layout.
    // Saved rows and multi-page layout lists retain their paging controls.
    bool StepCircuitFocus(int direction)
    {
        if(drawnPage!=CurrentPage || deskOpen || importPreview!=null || revisions!=null ||
            dialog==Dialog.Layouts && venueRoutes.Length>RoutesPerPage) return false;
        int count=circuitChoices.Count;
        for(int i=0;i<count;i++)
        {
            if(!circuitChoices[i].Card.Encloses(padArea)) continue;
            var next=circuitChoices[(i+direction+count)%count].Open;
            if(next!=padArea) PlayCue(Cue.Focus);
            padArea=next;
            QueueRedraw();
            return true;
        }
        return false;
    }

    void DrawLibraryCircuits(float x,float y,float trim,float width)
    {
        const int columns=7;
        float row=(320-2*trim)/3;
        float step=(width+8)/columns;
        circuitChoices.Clear();
        if(visibleVenues.Length==0)
            Center("No matching venues",new(x,y,width,row),16,Dim,bold);
        for(int i=0;i<visibleVenues.Length;i++)
        {
            var course=visibleVenues[i];
            var road=LibraryMap(course);
            // Hotlap keeps its one-press route into the garage.
            bool initial=choosingHotlap && libraryQuery.Length==0 && libraryOrder==LibraryOrder.Name
                ? course==examples[0] : i==0;
            Rect2 card=new(x+i%columns*step,y+i/columns*row,step-8,row-8);
            circuitChoices.Add((card,card));
            bool lit=Hot(card) || (keyboardFocus || usingPad) && card.Encloses(padArea);
            Box(card,lit?Hover:Ink,10);
            DrawCircuitArt(course,road,new(card.Position+new Vector2(3,3),new(card.Size.X-6,card.Size.Y-43)),lit);
            float left=card.Position.X+9,bottom=card.End.Y;
            var (routes,hint)=course.VenueId switch
            {
                Heathrow.Id=>("GP  ·  Club  ·  Runway","Explore Heathrow GP, Club and Runway"),
                Antwerp.Id=>("GP  ·  Historic  ·  Docks","Explore Antwerp GP, Historic and Docks"),
                Snetterton.Id=>("300  ·  200  ·  100","Explore Snetterton 300, 200 and 100"),
                Daytona.Id=>("Oval  ·  2 road layouts","Explore "+Daytona.Venue),
                Indianapolis.Id=>("Oval  ·  GP  ·  3 more","Explore "+Indianapolis.Venue),
                Monza.Id=>("GP  ·  1955  ·  Oval","Explore Monza GP, 1955 and Oval"),
                Fiorano.Id=>("Veloce  ·  Lenta","Explore Fiorano Veloce and Lenta"),
                Lommel.Id=>("2 tracks  ·  Test ground","Explore Ford Lommel Handling, High Speed and Test Ground"),
                BrandsHatch.Id=>("Indy  ·  GP","Explore Brands Hatch Indy and Grand Prix"),
                Donington.Id=>("National  ·  GP","Explore Donington Park National and Grand Prix"),
                Kestrel.Id=>("GP  ·  Club","Explore Kestrel Ridge GP and Club"),
                _=>("","")
            };
            if(routes.Length!=0)
            {
                string shortName=course.VenueId switch {
                    Daytona.Id=>"Daytona",Indianapolis.Id=>"Indianapolis",_=>course.VenueName! };
                Label(shortName,left,bottom-29,13,Text,bold,0,card.Size.X-29);
                Icon("next",new(card.End.X-13,bottom-29),High,14);
                if(libraryOrder!=LibraryOrder.Name)
                {
                    var length=new Rect2(card.End.X-68,card.Position.Y+5,62,17);
                    Box(length,new Color("071124dd"),4);
                    Center($"{Number(road.Length/1000,"0.000")} km",length,10,White,medium);
                }
                Label(routes,left,bottom-13,card.Size.X<140?10:11,Dim,medium,0,card.Size.X-14);
                Register(card,()=>ShowVenue(course),hint,initial?PadFocus.Initial:PadFocus.Item);
                continue;
            }
            Label(course.Name,left,bottom-29,13,Text,bold,0,card.Size.X-16);
            if(course.VenueId==Suzuka.Id)
            {
                DrawBadge(new(card.End.X-67,bottom-36,21,14),KerbStyle.From(course));
                Label("JAPAN",card.End.X-40,bottom-29,10,Dim,bold);
            }
            Label($"{Number(road.Length/1000,"0.000")} km · {road.Corners}T",left,bottom-12,10,Dim,medium,0,card.Size.X-58);
            Register(card,()=>OpenVenueCircuit(course.Copy()),"Open circuit  ·  "+course.Name,
                initial?PadFocus.Initial:PadFocus.Item);
            Button(new(card.End.X-47,bottom-22,42,20),"Copy",()=>CopyTrack(course),hint:"Copy track  ·  "+course.Name);
        }
        var create=new Rect2(x+Math.Min(width-630,313),y-91,136,36);
        Button(create,"New circuit",BlankCircuit,"plus",true,"Start a blank circuit");
    }

    // Compose the graphic separately from the scene. The same background can
    // be used after renaming a route or changing theme and input device.
    void DrawCircuitArt(Circuit course,Layout road,Rect2 area,bool lit,string? label=null,int route=0)
    {
        bool tiny=area.Size.Y<58, full=label!=null;
        float x=area.Position.X,y=area.Position.Y,w=area.Size.X,h=area.Size.Y;
        var image=Postcard(course);
        Box(area,new Color("1d3043"));
        if(image!=null)
        {
            Vector2 size=image.GetSize();
            float scale=Math.Max(w/size.X,h/size.Y)*(lit?1.04f:1);
            var extent=area.Size/scale;
            DrawTextureRectRegion(image,area,new Rect2((size-extent)/2,extent));
        }
        var night=new Color("07122b");
        DrawPolygon([area.Position,new(area.End.X,y),area.End,new(x,area.End.Y)],
            [new(night,.04f),new(night,.02f),new(night,.46f),new(night,.72f)]);
        Color tint=course.VenueId switch { Heathrow.Id=>new("4be6ee"),Antwerp.Id=>new("ffad54"), Snetterton.Id=>new("b4ed73"), Suzuka.Id=>new("ff7069"),
            Kestrel.Id=>new("51e8d4"), Monza.Id=>new("8af898"), Fiorano.Id=>new("ff8275"), Lommel.Id=>new("73cdff"),
            BrandsHatch.Id=>new("ff8275"), Donington.Id=>new("73cdff"),
            _=>course.Forest?new("84ffc4"):new("ffdf67") };
        if(full)
        {
            Box(new(x,y,Math.Max(105,Measure(label!,11,bold)+51),24),new Color("071124dd"));
            Label(route.ToString("00"),x+9,y+12,13,tint,bold);
            Label(label!,x+35,y+12,11,White,bold);
            KerbSample(new(area.End.X-74,y+8,64,9),KerbStyle.From(course),2);
        }
        if(road.Road.Length<2 || road.Length<1)
        {
            Center("Draft",area,14,White,bold);
            return;
        }
        // Keep the real road proportions. Outline and timing dot remain
        // readable across both bright sky and dark tree lines.
        var (lo,hi)=Bounds(road);
        float margin=tiny?6:11, cap=full?24:0;
        float fit=Math.Min((w-2*margin)/Math.Max(hi.X-lo.X,1),(h-2*margin-cap)/Math.Max(hi.Y-lo.Y,1));
        Vector2 centre=area.GetCenter()+new Vector2(0,cap*.5f);
        Vector2 At(Sample sample)=>centre+Screen(sample.Position-(lo+hi)*.5f)*fit;
        int stride=Math.Max(1,road.Road.Length/(tiny?110:260));
        var trace=new Vector2[(road.Road.Length-2)/stride+2];
        for(int i=0;i<trace.Length-1;i++) trace[i]=At(road.Road[i*stride]);
        trace[^1]=At(road.Road[^1]);
        float thickness=tiny?2:full?4:3;
        DrawPolyline(trace,new Color("071124ce"),thickness+(tiny?2:4),true);
        DrawPolyline(trace,lit?tint:White,thickness,true);
        int start=Array.FindIndex(road.Road,p=>p.Distance>=road.StartDistance);
        var pin=At(road.Road[Math.Max(0,start)]);
        Dot(pin,thickness+2,new Color("0d1426"));
        Dot(pin,thickness+1,lit?White:tint);
        if(lit) Box(new(x,area.End.Y-3,w,3),tint);
    }
}
