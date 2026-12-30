using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TrackLab;

public partial class Studio
{
    readonly Circuit[] airfield=Heathrow.Create(),city=Antwerp.Create(),snetterton=Snetterton.Create();
    readonly Circuit[] indianapolis=Indianapolis.All(),daytona=Daytona.All();
    readonly Circuit kyalami=Kyalami.Create(),suzuka=Suzuka.Create();
    readonly Circuit[] kestrel=[Kestrel.GrandPrix(),Kestrel.Club()];
    readonly Circuit[] monza=Monza.Create(), fiorano=Fiorano.Create(), lommel=Lommel.Create();
    readonly Circuit[] brandsHatch=BrandsHatch.Create(), donington=Donington.Create();
    IEnumerable<Circuit> StockCircuits=>examples.Concat(airfield).Concat(city).Concat(snetterton)
        .Append(kyalami).Append(suzuka).Concat(kestrel).Concat(monza).Concat(fiorano).Concat(lommel).Concat(indianapolis).Concat(daytona)
        .Concat(brandsHatch).Concat(donington);
    readonly record struct VenueRoute(Circuit Design,string Source);
    VenueRoute[] venueRoutes=[];
    readonly Dictionary<Circuit,Layout> venueMaps=new();
    int venuePage,venueOriginPage;
    Rect2 venueOriginArea;
    bool addingLayout;
    const int RoutesPerPage=3;

    static bool HasVenueName(Circuit c) => !c.PrivatePreview && !string.IsNullOrWhiteSpace(c.Name) &&
        (c.VenueId!=null || !string.Equals(c.Name.Trim(),"Untitled",StringComparison.OrdinalIgnoreCase));
    static bool CanBranch(Circuit c) => !Lommel.IsTestGround(c) && HasVenueName(c) && c.Points.Count>0;

    void ShowVenue(Circuit source,bool current=false)
    {
        venueOriginPage=page;
        venueOriginArea=dialog==Dialog.Library && (keyboardFocus || usingPad) ? padArea : default;
        var routes=new List<VenueRoute>();
        string venue=ProjectStore.VenueKey(source);
        foreach(var c in StockCircuits)
            if(ProjectStore.VenueKey(c)==venue)
                routes.Add(new(c,"ORIGINAL"));
        if(source.VenueId==Lommel.Id)
        {
            groundSelection=carClass;
            routes.Add(new(Lommel.TestGround(),"FREE DRIVE"));
        }
        foreach(var c in store.LayoutsAt(source))
            routes.Add(new(c,"SAVED"));
        // The current design can be an unchanged example or a saved layout.
        // Only offer a separate working version when it contains real edits.
        if(current && !routes.Any(r=>r.Design.Name==source.Name &&
            r.Design.Width==source.Width && r.Design.Closed==source.Closed &&
            r.Design.PitSegment==source.PitSegment && r.Design.PitSide==source.PitSide &&
            r.Design.Forest==source.Forest && r.Design.AutoKerbs==source.AutoKerbs &&
            r.Design.VenuePaving==source.VenuePaving && r.Design.Paving==source.Paving && r.Design.PatchSeed==source.PatchSeed &&
            KerbStyle.From(r.Design)==KerbStyle.From(source) && r.Design.Points.SequenceEqual(source.Points) &&
            (r.Design.Props??[]).SequenceEqual(source.Props??[]) &&
            PostcardCache.Key(r.Design)==PostcardCache.Key(source)))
            routes.Insert(0,new(source.Copy(),"WORKING DESIGN"));
        if(routes.Count==0) { Notify("That circuit could not be opened"); return; }
        venueRoutes=routes.ToArray();
        Open(Dialog.Layouts);
        ShowRoutePage(0);
    }

    void ShowRoutePage(int next)
    {
        venuePage=next;
        venueMaps.Clear();
        foreach(var row in venueRoutes.Skip(venuePage*RoutesPerPage).Take(RoutesPerPage))
            if(!Lommel.IsTestGround(row.Design)) venueMaps[row.Design]=Geometry.Build(row.Design);
        padArea=default;
        QueueRedraw();
    }

    void BranchLayout(Circuit source)
    {
        if(!CanBranch(source)) return;
        CopyTrack(ProjectStore.NewLayout(source));
        addingLayout=true;
        nameBox.Text=store.SuggestLayoutName(source,ReservedTrackNames());
        nameBox.SelectAll();
    }

    void DrawVenueLayouts()
    {
        var source=venueRoutes[0].Design;
        var venue=source.VenueName??source.Name;
        bool airport=source.VenueId==Heathrow.Id;
        Vector2 size=new(900,496);
        Rect2 body=new((Size-size)/2,size);
        Register(body);
        FloatBox(body,15);
        Box(body,Panel,15);
        float x=body.Position.X+26,y=body.Position.Y,r=body.End.X-26;
        IconButton(new(x,y+21,36,36),"back",CancelDialog,"Back to library  ·  Esc");
        Label(venue,x+48,y+38,23,Text,bold,0,540);
        Label(airport?"LONDON   /   CLOSED AIRFIELD":source.VenueId==Antwerp.Id?"BELGIUM   /   CITY STREETS":source.VenueId==Snetterton.Id?"NORFOLK   /   ENGLAND":
            source.VenueId==Kyalami.Id?"MIDRAND   /   SOUTH AFRICA":source.VenueId==Suzuka.Id?"MIE   /   JAPAN":
            source.VenueId==Monza.Id?"LOMBARDY   /   ITALY":source.VenueId==Fiorano.Id?"MARANELLO   /   ITALY":
            source.VenueId==Indianapolis.Id?"INDIANA   /   USA":source.VenueId==Daytona.Id?"FLORIDA   /   USA":
            source.VenueId==Lommel.Id?"LIMBURG   /   BELGIUM":
            source.VenueId==BrandsHatch.Id?"KENT   /   ENGLAND":
            source.VenueId==Donington.Id?"LEICESTERSHIRE   /   ENGLAND":
            source.VenueId==Kestrel.Id?"FICTIONAL   /   FOREST CIRCUIT":"CIRCUIT LAYOUTS",r,y+39,12,High,bold,1);
        Label(airport?"One pit straight, three routes. Pick a layout or design your own across the apron.":
            source.VenueId==Antwerp.Id?"From the Scheldt quays to the old town and the docks. Start on the south quay.":
            source.VenueId==Snetterton.Id?"Choose the full circuit, the shorter 200 or the independent 100 infield loop.":
            source.VenueId==Monza.Id?"Race through the park, climb the banking or link both in a ten-kilometre lap.":
            source.VenueId==Fiorano.Id?"Try both entries to the private test course. The pit straight runs under the bridge.":
            source.VenueId==Lommel.Id?"Choose a circuit or take any car onto the test ground for an untimed drive.":
            source.VenueId==BrandsHatch.Id?"Both routes drop down Paddock Hill. At Surtees, turn back or head into the woods.":
            source.VenueId==Donington.Id?"Sweep through Craner Curves, then choose the Roberts shortcut or the Melbourne loop.":
            source.VenueId==Indianapolis.Id?"Cross the Yard of Bricks on the oval or explore four infield routes over two pages.":
            source.VenueId==Daytona.Id?"Try the 31° banking or head into the infield. The 2021 route adds a frontstretch chicane.":
            source.VenueId==Kestrel.Id?"Both routes pass under the bridge after Turn 1 and cross it on the way back.":
            "Open a route to edit it, or create a layout to try a different course at this venue.",x,y+80,15,Dim);
        int start=venuePage*RoutesPerPage;
        circuitChoices.Clear();
        for(int i=0;i<RoutesPerPage && i+start<venueRoutes.Length;i++)
        {
            var row=venueRoutes[start+i];
            var c=row.Design;
            Rect2 card=new(x+i*286,y+108,276,303);
            float left=card.Position.X+15;
            bool lit=Hot(card) || (keyboardFocus || usingPad) && card.Encloses(padArea);
            if(lit) Box(card.Grow(2),Accent,14);
            Box(card,Ink,12);
            if(Lommel.IsTestGround(c)) { DrawTestGroundCard(card); continue; }
            var l=venueMaps[c];
            DrawCircuitArt(c,l,new(card.Position+new Vector2(4,4),new(268,133)),lit,row.Source,start+i+1);
            string name=c.VenueId==Indianapolis.Id && c.Name.StartsWith("Indianapolis ",StringComparison.Ordinal)
                ? c.Name[13..] : c.Name;
            Label(name,left,y+268,name.Length>19?17:22,Text,bold,0,246);
            // Some named turns span several geometry knots and AI braking zones.
            string turns=row.Source=="ORIGINAL" ? c.Name switch {
                "Snetterton 300"=>"12 named corners",
                "Snetterton 200"=>"8 named corners",
                "Snetterton 100"=>"5 named corners",
                BrandsHatch.Indy=>"7 named corners",
                BrandsHatch.GrandPrix=>"11 named corners",
                Donington.National=>"10 named corners",
                Donington.GrandPrix=>"12 named corners",
                _=>$"{l.Corners} turns" } : $"{l.Corners} turns";
            Label($"{Number(l.Length/1000,"0.000")} km  ·  {turns}  ·  {Number(c.Width)} m",left,y+295,13,Dim);
            string caption=row.Source=="ORIGINAL" && airport ? c.Name switch {
                "Heathrow GP"=>"Linked turns around the terminal",
                "Heathrow Club"=>"A tight infield sprint",
                _=>"Two long straights, fast sweepers" }
                : row.Source=="ORIGINAL" && c.VenueId==Indianapolis.Id ? (start+i) switch {
                    0=>"Four turns with 9.2° banking",1=>"Grand Prix course from 2014",
                    2=>"US Grand Prix • 2002–07",3=>"Sports cars • 2008–13",_=>"Club racing • 2017 and 2021" }
                : row.Source=="ORIGINAL" && c.VenueId==Daytona.Id ? i switch {
                    0=>"High banks around Lake Lloyd",1=>"Endurance course",_=>"Two chicanes • 2021" }
                : row.Source=="ORIGINAL" && c.VenueId==Antwerp.Id ? i switch {
                    0=>"Quays, old town and harbour",
                    1=>"A sprint beneath the cathedral",
                    _=>"Head north past the MAS" }
                : row.Source=="ORIGINAL" && c.VenueId==Snetterton.Id ? c.Name switch {
                    "Snetterton 300"=>"Full course with infield",
                    "Snetterton 200"=>"Wilson to Chapman shortcut",
                    _=>"Infield loop via Firmans" }
                : row.Source=="ORIGINAL" && c.VenueId==Kyalami.Id ? "Leeukop crest to Mineshaft"
                : row.Source=="ORIGINAL" && c.VenueId==Suzuka.Id ? "The Esses, Spoon and 130R"
                : row.Source=="ORIGINAL" && c.VenueId==Monza.Id ? i switch {
                    0=>"Lesmo, Ascari and Parabolica", 1=>"Road course and banked ring", _=>"High-speed ring only" }
                : row.Source=="ORIGINAL" && c.VenueId==Lommel.Id ? (i==0?"Track 7 · Forest handling":"Track 5 · Banked test oval")
                : row.Source=="ORIGINAL" && c.VenueId==BrandsHatch.Id ? (i==0?"McLaren and Clearways":"Pilgrims Drop and Hawthorn")
                : row.Source=="ORIGINAL" && c.VenueId==Donington.Id ? (i==0?"Roberts chicane":"Melbourne and Goddards")
                : row.Source=="ORIGINAL" && c.VenueId==Fiorano.Id ? (i==0?"Fast opening sweep":"Tighter first hairpin")
                : row.Source=="ORIGINAL" && c.VenueId==Kestrel.Id ?
                    (c==kestrel[0]?"Summit hairpin and forest esses":"Valley loop and banked return")
                : !c.Closed?"Open draft":l.Conflict!=null?"Check course in Design":"Closed circuit";
            Label(caption,left,y+324,13,Dim,null,0,246);
            var open=new Rect2(left,y+352,103,40);
            circuitChoices.Add((card,open));
            Button(open,choosingHotlap && c.Closed?"Drive":"Open",()=>OpenVenueCircuit(c.Copy()),primary:true,
                hint:"Open layout  ·  "+c.Name,padDefault:i==0);
            Button(new(left+111,y+352,135,40),"New layout",CanBranch(c)?()=>BranchLayout(c):null,
                hint:"New layout from "+c.Name);
        }
        menuList=new(x,y+107,r-x,370);
        int pages=(venueRoutes.Length+RoutesPerPage-1)/RoutesPerPage;
        Label("A new layout keeps its own corners, kerbs and pit settings.",x,y+453,14,Dim);
        if(source.VenueId is BrandsHatch.Id or Donington.Id)
            Label("Map data © OpenStreetMap contributors   ·   openstreetmap.org/copyright",x,y+476,12,Dim);
        if(usingPad && pages==1 && venueRoutes.Length>1)
            Label("LB / RB   Change layout",r,y+453,12,Dim,medium,1);
        if(pages>1)
        {
            Label(usingPad?"LB / RB   Change page":"PgUp / PgDn   Change page",r-157,y+453,12,Dim,medium,1);
            Label($"{venuePage+1} / {pages}",r-99,y+453,14,Text,bold,1);
            IconButton(new(r-86,y+434,38,38),"back",venuePage>0?()=>ShowRoutePage(venuePage-1):null,"Previous layouts");
            IconButton(new(r-38,y+434,38,38),"next",venuePage+1<pages?()=>ShowRoutePage(venuePage+1):null,"More layouts");
        }
    }

    void ClearVenue()
    {
        venueRoutes=[];
        venueMaps.Clear();
    }
}
