using System.Diagnostics;
using System.Numerics;
using TrackLab;

foreach(var flag in Enum.GetValues<CircuitFlag>())
{
    int pieces=0, layer=0;
    CircuitFlags.Paint(flag,null,null,null,(a,b,c,d,ink)=>
    {
        pieces++;
        Check(new[]{a,b,c,d}.All(p=>p.X is >=0 and <=1 && p.Y is >=0 and <=1) &&
            ink<=0xffffff && a!=b && b!=c && c!=d && d!=a,"invalid flag component "+flag);
    },next=>
    {
        Check(next==layer+1 && next<=2 && pieces>0, "Invalid 3D badge overlay "+flag);
        layer=next;
    });
    Check(flag==CircuitFlag.None?pieces==0:pieces is >=2 and <=24,"flag geometry budget "+flag);
}

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
}

static void CheckSamples(Sample[] samples, Circuit c)
{
    float previous = -1;
    foreach (var s in samples)
    {
        Check(float.IsFinite(s.Position.X) && float.IsFinite(s.Position.Y), "Invalid coordinate");
        Check(float.IsFinite(s.Height) && float.IsFinite(s.Grade), "Invalid elevation profile");
        Check(MathF.Abs(s.Tangent.Length() - 1f) < .001f, "Non-unit tangent");
        Check(float.IsFinite(s.Distance) && s.Distance > previous, "Non-increasing distance");
        Check(s.Segment >= 0 && s.Segment < c.Points.Count, "Invalid segment");
        previous = s.Distance;
    }
}

var examples = Examples.All();
var suzuka=Geometry.Build(Suzuka.Create());
Check(suzuka.Conflict==null && suzuka.HasBridge && suzuka.Corners==18 &&
    MathF.Abs(suzuka.Length-5807)<1 && suzuka.Pit.Length>1 &&
    suzuka.Road.Any(p=>p.UnderBridge && suzuka.TurnNumber(p.Segment)==9) &&
    suzuka.Road.Any(p=>p.OnBridge && suzuka.TurnNumber(p.Segment)==14),
    "Suzuka needs the West Straight above the exit of Degner 2");
Check(examples.Length >= 6, "Missing presets");
Check(examples.Any(c => c.Forest && Geometry.Build(c).Length is > 5000 and < 5300), "Missing GP layout");
Check(examples.Any(c => c.Name == "Spa-Francorchamps"), "Missing Spa");
Check(examples.Any(c => c.Name == "Circuit Zolder"), "Missing Zolder");
Check(examples[6].Name=="Highbank Oval" && examples[7].Name=="Meadow Club","Missing oval or club");
var oval=Geometry.Build(examples[6]);
Check(oval.Road.Min(s=>s.Banking)==-14 && oval.Road.Max(s=>s.Banking)==0 &&
      oval.Pit.All(s=>s.Banking==0) && Geometry.BankingAt(oval,oval.StartDistance)==0,
    "Oval banking must leave the pit straight level");
Check(Geometry.BankingAt(oval,-1)==Geometry.BankingAt(oval,oval.Length-1) &&
      Math.Abs(Geometry.BankingAt(oval,0)+14)<.001f,"Banking seam");
Check(oval.Road.Count(s=>s.Banking<-13)>400,"Compound corner lost its banking");
var ovalSigns=TrackEquipment.Markers(examples[6],oval);
Check(ovalSigns.Length==8 && ovalSigns.All(s=>s.Corner is 1 or 3),
    "A continuous banked turn should have one countdown from the straight");
var reverseBank=examples[6].Copy();
reverseBank.Points[0]=reverseBank.Points[0] with { Banking=18 };
Check(Geometry.Build(reverseBank).Road[0].Banking==18 && examples[6].Points[0].Banking==-14,
    "Independent banking edit");
var heathrow = Heathrow.Create();
Check(heathrow.Select(c=>c.Name).SequenceEqual(["Heathrow GP","Heathrow Club","Heathrow Runway"]) &&
    heathrow.All(c=>c.VenueId==Heathrow.Id && c.VenueName==Heathrow.Venue && c.Flag==CircuitFlag.UK &&
        c.Pattern==KerbPattern.Grouped && c.KerbEmblem) &&
    heathrow.DistinctBy(c=>c.KerbStripe).Count()==3 &&
    heathrow.DistinctBy(c=>c.KerbMark).Count()==3, "Heathrow layouts and paint");
var airfield = heathrow.Select(Geometry.Build).ToArray();
Check(airfield[0].Length>7000 && airfield[1].Length is >2600 and <3300 &&
    airfield[2].Road.Count(s=>s.Position.Y==Heathrow.North && s.Tangent==-Vector2.UnitX)>900,
    "Heathrow needs the full GP, short club and uninterrupted runway");
Check(airfield.All(l=>l.Conflict==null && l.PitSegment==0 && l.PitSide==-1 &&
    l.Pit.SequenceEqual(airfield[0].Pit) && l.StartDistance==airfield[0].StartDistance &&
    l.Road.All(s=>Math.Abs(s.Position.X)>400 || Math.Abs(s.Position.Y)>170)),
    "Heathrow routes must share their pit, grid and clear terminal apron");
var edited = Heathrow.Create();
edited[0].Points.RemoveAt(0);
Check(edited[1].Points[0]==heathrow[0].Points[0] && Heathrow.Create()[0].Points.SequenceEqual(heathrow[0].Points),
    "Editing one airfield route must leave the others and the template intact");
{
    var c=new Circuit {Name="Crossings",Width=14,PitSide=-1,PitSegment=0,Closed=true,
        Points=[new(-320,0,50),new(320,0,50),new(320,300,50),new(-320,300,50)]};
    var clear=Geometry.Build(c);
    c.Props=[new(PropKind.Grandstand,-108,0,25){Width=98,Length=38},
        new(PropKind.Tree,-80,10,82){Width=20,Length=14},
        new(PropKind.Lake,91,58,27){Width=139,Length=69},
        new(PropKind.Pond,-21,77,82){Width=18,Length=112},
        new(PropKind.Aircraft,193,2,28){Width=75,Length=56}];
    c.Rivers=[[new(-146,105,6),new(-66,42,12),new(-25,-65,16),new(41,-49,14),
        new(24,22,18),new(88,56,31),new(101,123,24)]];
    var built=Geometry.Build(c);
    Check(built.Road.SequenceEqual(clear.Road) && built.Pit.SequenceEqual(clear.Pit),"Protected deck position drift");
    var surface=new DecorationField(c,built);
    static byte Read(DecorationField field,Vector2 point,int channel)
    {
        var tile=new Vector2(MathF.Floor(point.X/DecorationField.Tile),MathF.Floor(point.Y/DecorationField.Tile));
        int x=(int)tile.X-field.Left,y=(int)tile.Y-field.Top;
        if(x<0 || y<0 || x>=field.Columns || y>=field.Rows) return 0;
        int k=2*(x+y*field.Columns);
        if(field.Pages[k]==0) return 0;
        var local=(point/DecorationField.Tile-tile)*(field.Pitch-2);
        int u=(field.Pages[k]-1)*field.Pitch+1+(int)local.X;
        int v=(field.Pages[k+1]-1)*field.Pitch+1+(int)local.Y;
        return field.Pixels[2*(u+field.Side*v)+channel];
    }
    foreach(var sample in built.Road.Concat(built.Pit))
    {
        var p=sample.Position;
        if(Math.Abs(p.X)>100 || Math.Abs(p.Y)>32) continue;
        Check(Read(surface,p,0)==255,"Unprotected road or pit");
    }
    foreach(var sample in Watercourse.Sample(c.Rivers[0],1))
        Check(Read(surface,sample.Position,1)>160,"Gap at river centre");
    Check(Read(surface,new(-108,0),0)==255 && Read(surface,new(-108,15),0)==0,
        "Rotated grandstand must be cut only at the driving deck");
    Check(Read(surface,new(91,58),1)==255 && Read(surface,new(-21,77),1)==255 &&
        Read(surface,new(-21,105),1)==0,"Resized pond and lake footprints");
    var shiftedDeck=c.Copy();
    for(int i=0;i<2;i++) shiftedDeck.Points[i]=shiftedDeck.Points[i] with {Y=-160};
    var after=new DecorationField(shiftedDeck,Geometry.Build(shiftedDeck));
    Check(Read(after,new(-108,0),0)==0 && c.Props.SequenceEqual(shiftedDeck.Props!),
        "Road edit must uncover the same scenery");
    var limit=new Circuit { Rivers=[[new(-12_000,-60,2),new(12_000,-60,2)]] };
    Check(Watercourse.Error(limit.Rivers)==null,"Maximum length valid stream");
    var longest=new DecorationField(limit,Geometry.Build(limit));
    Check(longest.Side<=4096 && Enumerable.Range(-12000,24001).All(x=>Read(longest,new(x,-60),1)>128),
        "Narrow stream must span tile boundaries through the 24 km limit");
    var area=DecorationField.Bounds(c)!.Value;
    Check(area.Low.X<=-146 && area.High.X>=224 && area.High.Y>=135 && area.Low.Y<=-73,
        "Rotated scenery and variable banks in editor and card framing");
    Console.WriteLine("Designer field passed · deck, river continuity, rotated props, moving road.");
}

var clearance = new ClearanceMap();
clearance.Build(airfield[0],heathrow[0].Width/2);
bool Fits(TrackProp prop) => PropPlacement.Fits(prop,clearance,airfield[0]);
foreach (var kind in Enum.GetValues<PropKind>())
{
    Check(Fits(new(kind,0,0,45)) && !Fits(new(kind,-600,Heathrow.South,0)) &&
        !Fits(new(kind,-600,Heathrow.South-62,15)),kind+" needs road proximity advice near the asphalt and pit garages");
}
var hangar = new TrackProp(PropKind.Hangar,0,0,0);
var tree = new TrackProp(PropKind.Tree,65,0,0);
edited[0].Props = [hangar];
Check(!PropPlacement.ClearOfObjects(tree,edited[0]) && PropPlacement.ClearOfObjects(hangar,edited[0],0),
    "Overlap advice should flag existing objects, moving must ignore the object's previous position");
edited[0].Props![0] = hangar with { Angle=90 };
Check(PropPlacement.ClearOfObjects(tree,edited[0]) &&
    Vector2.Distance(PropPlacement.Forward(90),-Vector2.UnitX)<.001f, "Rotated apron and nose direction");
Check(!Fits(tree with { X=float.NaN }) && !Fits(tree with { Angle=float.PositiveInfinity }) &&
    !Fits(tree with { Kind=(PropKind)100 }), "Invalid scenery must be rejected before drawing");
var pond=new TrackProp(PropKind.Pond,0,0,0);
var lake=pond with { Kind=PropKind.Lake };
foreach (var body in new[]{pond,lake})
{
    Check(PropPlacement.WaterLevel(body,_=>5.4f,out float level) && Math.Abs(level-5.14f)<.01f,
        "Level water follows the local ground datum");
    Check(!PropPlacement.WaterLevel(body,v=>v.X*.03f,out _) &&
        !PropPlacement.WaterLevel(body,v=>v.LengthSquared()<30?3:0,out _) &&
        !PropPlacement.WaterLevel(body,_=>float.NaN,out _),
        "Reject sloping terrain, interior ridges and invalid heights");
    for (int angle=0;angle<360;angle++)
        Check(PropPlacement.Shore(body.Kind,angle*MathF.PI/180).LengthSquared() is >.5f and <1f,
            "The irregular bank stays inside the rotated footprint");
}
Check(!PropPlacement.WaterLevel(pond,p=>p.X*.015f,out _) &&
    PropPlacement.WaterLevel(pond with {Angle=90},p=>p.X*.015f,out _),
    "Shoreline validation follows the orientation of the basin");
Check(!PropPlacement.Overlaps(pond,new(41,0),Vector2.UnitX,2,2) &&
    PropPlacement.Overlaps(lake,new(41,0),Vector2.UnitX,2,2),
    "Pond and lake footprints differ");
var antwerp = Antwerp.Create();
var harbour = antwerp.Select(Geometry.Build).ToArray();
Check(antwerp.Select(c=>c.Name).SequenceEqual(["Antwerp GP","Antwerp Historic","Antwerp Docks"]) &&
    antwerp.All(c=>c.VenueId==Antwerp.Id && c.VenueName==Antwerp.Venue && c.Flag==CircuitFlag.Belgium) &&
    harbour[0].Length>6200 && harbour[1].Length is >3000 and <3600 &&
    harbour[2].Road.Min(p=>p.Position.Y)<-1200, "Antwerp GP, old town and harbour routes");
foreach (var l in harbour)
{
    Check(l.Conflict==null && l.Pit.SequenceEqual(harbour[0].Pit) && l.StartDistance==harbour[0].StartDistance,
        "Antwerp circuits share the same south quay pits and timing line");
    clearance.Build(l,antwerp[0].Width/2);
    Check(clearance.Fits(Vector2.Zero,Vector2.UnitX,70,62) && clearance.Fits(new(220,238),Vector2.UnitX,130,80) &&
        clearance.Fits(new(375,-712),Vector2.UnitX,180,204) && clearance.Fits(new(738,-745),Vector2.UnitX,304,200) &&
        clearance.Fits(new(517,-701),Vector2.UnitX,66,66) && clearance.Fits(new(473,455),Vector2.UnitX,92,76) &&
        clearance.Fits(new(162,177),Vector2.UnitX,20,20) && l.Road.All(s=>s.Position.X+.31f*s.Position.Y>-56),
        "Leave room for Het Steen, cathedral, both docks, MAS and Scheldt waterfront");
}
foreach (var circuit in examples.Concat(heathrow).Concat(antwerp))
{
    var layout = Geometry.Build(circuit);
    Check(layout.Road.DistinctBy(p=>p.Segment)
        .OrderBy(p=>(p.Distance-layout.StartDistance+layout.Length)%layout.Length)
        .Select(p=>layout.TurnNumber(p.Segment)).Where(n=>n>0)
        .SequenceEqual(Enumerable.Range(1,layout.Corners)),circuit.Name+" turn numbering from timing stripe");
    Console.WriteLine($"{circuit.Name}  {layout.Length:F1} m, {layout.Corners} bends, " +
        $"{layout.Road.Length} samples, {layout.Pit.LastOrDefault().Distance:F1} m pit, " +
        $"span {layout.PitSegment}, start {layout.StartDistance:F1} m");
    CheckSamples(layout.Road, circuit);
    CheckSamples(layout.Pit, circuit);
    Check(!layout.Intersects, "Overlap on " + circuit.Name);
    var boards = TrackEquipment.Markers(circuit, layout);
    Console.WriteLine($"Boards 300/200/100/50 m: {boards.Count(b => b.Metres == 300)}/" +
        $"{boards.Count(b => b.Metres == 200)}/{boards.Count(b => b.Metres == 100)}/{boards.Count(b => b.Metres == 50)}");
    Check(boards.Length > 0, "No distance boards for " + circuit.Name);
    Check(boards.SequenceEqual(TrackEquipment.Markers(circuit, layout)), "Placement must be deterministic");
    var gantry = TrackEquipment.Gantry(layout);
    Check(Vector2.Dot(gantry.Tangent, layout.Pit[0].Tangent) > .9999f &&
        Math.Abs(gantry.Height - Geometry.HeightAt(layout,gantry.Distance)) < .001f, "Gantry alignment");
    foreach (var b in boards)
    {
        Check(b.Metres is 50 or 100 or 200 or 300 && b.Side is -1 or 1, "Invalid marker");
        Check(b.Distance >= 0 && b.Distance < layout.Length, "Unwrapped board distance");
        Check(layout.Pit.All(p => Vector2.Distance(p.Position, b.Position) > 8), "Marker intrudes on pit lane");
        Check(layout.Road.All(p => Vector2.Distance(p.Position, b.Position) > circuit.Width/2 + 3.5f),
            "Marker intrudes on another road");
    }
    // Two collinear knots bound Briarfall's concrete strip without adding bends.
    int expectedTurns=circuit.Name switch { "Circuit Zolder"=>16, "Briarfall Park"=>15, _=>circuit.Points.Count };
    Check(layout.Corners == expectedTurns, "Unexpected number of bends");
    float relief = layout.Road.Max(p => p.Height) - layout.Road.Min(p => p.Height);
    float steepest = layout.Road.Max(p => MathF.Abs(p.Grade));
    Console.WriteLine($"Elevation range {relief:F1} m, peak grade {steepest:P1}");
    Check(steepest < .21f, "Excessive gradient");
    if (circuit.Name == "Spa-Francorchamps")
        Check(Math.Abs(layout.Length-7004) < 1 && relief == 101.5f && steepest > .12f, "Spa dimensions");
    if (circuit.Name == "Circuit Zolder")
        Check(Math.Abs(layout.Length-4011) < 1 && relief == 10.5f && steepest > .04f, "Zolder dimensions");
    Check(layout.Pit.Length > 0, "Missing pit");
    Check(layout.Pit.All(s => s.Segment == layout.PitSegment), "Pit detached from segment");
    Check(Vector2.Dot(layout.Pit[0].Tangent, layout.Pit[^1].Tangent) > .9999f, "Pit merge mismatch");
    Check(layout.Road[^1] == (layout.Road[0] with { Distance = layout.Length }), "Open seam");
    Check(Math.Abs(Geometry.HeightAt(layout, -10) - Geometry.HeightAt(layout, layout.Length-10)) < .001f, "Height wrap");
    Check(layout.Pit.All(p => Math.Abs(p.Height - Geometry.HeightAt(layout, layout.StartDistance)) < .001f), "Pit mismatch");
    foreach (var k in layout.Road.GroupBy(p => p.Segment))
        Check(Math.Abs(k.First().Height - circuit.Points[k.Key].Elevation) < .001f, "Wrong knot elevation");
    Check(layout.Road.Any(s => s.LeftKerb) && layout.Road.Any(s => s.RightKerb), "Missing auto kerbs");
    var route = new RaceLine(circuit, layout);
    Check(route.Positions.Length == layout.Road.Length && route.Speeds.Length == layout.Road.Length, "Route indexing");
    Check(route.Positions[0] == route.Positions[^1] && route.Speeds[0] == route.Speeds[^1], "Route seam");
    Check(route.Sectors.Length == 2 && route.Sectors[0] > .27f*layout.Length && route.Sectors[0] < .40f*layout.Length
        && route.Sectors[1] > .60f*layout.Length && route.Sectors[1] < .73f*layout.Length, "Sector spacing");
    Check(route.Speeds.Min() > 5 && route.Speeds.Max() <= 80 && route.Speeds.Max() - route.Speeds.Min() > 12,
        "Speed plan lacks braking or acceleration");
    float left = 0, right = 0, time = 0;
    for (int i = 1; i < layout.Road.Length; ++i)
    {
        var a = layout.Road[i - 1];
        var b = layout.Road[i];
        Check(Vector2.Distance(a.Position, b.Position) <= 2.01f, "Sampling gap");
        Check(Vector2.Dot(a.Tangent, b.Tangent) > .995f, "Abrupt tangent change");
        Check(Math.Abs(b.Grade-a.Grade) < .03f, "Discontinuous grade");
        Check(Math.Abs(b.Banking-a.Banking)<1.9f && float.IsFinite(b.Banking),"Discontinuous roll");
        var shift = route.Positions[i] - b.Position;
        Check(shift.Length() < circuit.Width*.5f - 1.4f, "Race line outside safe margin");
        float offset = Vector2.Dot(shift, new Vector2(-b.Tangent.Y, b.Tangent.X));
        left = Math.Min(left, offset);
        right = Math.Max(right, offset);
        float ds = Vector2.Distance(route.Positions[i-1], route.Positions[i]);
        float u = route.Speeds[i-1], v = route.Speeds[i];
        Check(v*v-u*u <= 2*6*ds+.01f && u*u-v*v <= 2*12*ds+.01f, "Impossible acceleration or braking");
        time += 2*ds/(u+v);
    }
    Console.WriteLine($"GT reference {time:F2} s, {route.Speeds.Min():F1}–{route.Speeds.Max():F1} m/s, " +
        $"offsets {left:F1}–{right:F1} m, sectors end at {route.Sectors[0]:F0} and {route.Sectors[1]:F0} m");
    Check(left < -2 && right > 2, "Route does not use road width");
}

var box = new Circuit
{
    Points = new() { new(0, 0, 40), new(500, 0, 40), new(500, 300, 40), new(0, 300, 40) },
    Closed = true
};
var lap = Geometry.Build(box);
Check(MathF.Abs(lap.Length - (1600 - 8 * 40 + MathF.Tau * 40)) < .001f, "Incorrect analytical length");
Check(lap.Road[0].RightKerb && !lap.Road[0].LeftKerb, "Clockwise apex kerb");
Check(lap.PitSegment == 0 && lap.Pit[lap.Pit.Length / 2].Position.Y == 28f, "Incorrect automatic pit");
Check(!lap.Intersects, "False intersection along seam");
var signs = TrackEquipment.Markers(box,lap);
var braking = signs.Where(s => s.Corner == 1).ToArray();
Check(braking.Select(b => b.Metres).SequenceEqual(new[] {300, 200, 100, 50}), "Full braking sequence");
foreach (var sign in braking)
    Check(sign.Side == -1 && Math.Abs(sign.Position.X - (460 - sign.Metres)) < .001f,
        "Sign not measured from fitted corner entry");
Check(signs.Where(s => s.Corner == 0).All(s => s.Distance > lap.Length - 260),
    "Braking approach through road seam");
var kink=box.Copy();
kink.Points.Insert(1,new(250,10,40,Elevation:18));
kink.PitSegment=3;
var kinkLayout=Geometry.Build(kink);
var lead=TrackEquipment.Markers(kink,kinkLayout).Single(b=>b.Corner==2 && b.Metres==300);
Check(lead.Forward.Y>0 && lead.Distance<kinkLayout.Road.First(s=>s.Segment==1).Distance,
    "Marker must follow the local approach before a gentle kink");
kink.Points[1]=new(250,145,35);
Check(!TrackEquipment.Markers(kink,Geometry.Build(kink)).Any(b=>b.Corner==2 && b.Metres==300),
    "Counted back through a preceding corner");
var resized = box.Copy();
resized.Points[1] = resized.Points[1] with { Radius = 70 };
var moved = TrackEquipment.Markers(resized, Geometry.Build(resized)).Single(s => s.Corner == 1 && s.Metres == 100);
Check(Math.Abs(moved.Position.X - 330) < .001f, "Recalculate sign after editing corner radius");
var target = braking[0];
var near = target.Position - target.Forward*6;
var far = target.Position + target.Forward*6;
Check(target.Struck(near,far,Vector2.UnitX,1,2.4f), "Missed high-speed board impact");
Check(target.Struck(far,near,-Vector2.UnitX,1,2.4f), "Missed reverse board impact");
Check(!target.Struck(near+Vector2.UnitY*2.5f,far+Vector2.UnitY*2.5f,Vector2.UnitX,1,2.4f),
    "Off-track near miss triggered an impact");
Check(target.Struck(near+Vector2.UnitY*2.5f,far+Vector2.UnitY*2.5f,Vector2.UnitY,1,2.4f),
    "Sideways car missed the board");
box.PitSide = -1;
box.PitSegment = 1;
lap = Geometry.Build(box);
Check(lap.PitSegment == 1 && lap.Pit[lap.Pit.Length / 2].Position.X == 528f, "Incorrect manual pit");
box.PitEnabled = false;
Check(Geometry.Build(box).Pit.Length > 0, "Legacy designs must also get a pit lane");
box.AutoKerbs = false;
Check(Geometry.Build(box).Road.All(s => !s.LeftKerb && !s.RightKerb), "Cannot disable kerbs");
box.Points[0] = box.Points[0] with { Kerb = KerbMode.Both };
var manual = Geometry.Build(box);
Check(manual.Road[0].LeftKerb && manual.Road[0].RightKerb, "Manual override");
box.AutoKerbs = true;
box.Points[0] = box.Points[0] with { Kerb = KerbMode.None };
var suppressed = Geometry.Build(box);
Check(!suppressed.Road[0].LeftKerb && !suppressed.Road[0].RightKerb, "Manual suppression");
box.Points[1] = box.Points[1] with { Radius = 10_000 };
Check(Geometry.Build(box).Radii[1] < 300f && box.Points[1].Radius == 10_000, "Radius fitting mutated design");

var tight = new Circuit { Closed = true, Points = new()
    { new(0, 0, 200), new(100, 0, 200), new(100, 100, 200), new(0, 100, 200) } };
var fitted = Geometry.Build(tight);
Check(fitted.Radii[0] == fitted.Radii[1] && MathF.Abs(fitted.Radii[2]-49.75f) < .001f, "Inconsistent radius fitting");
Check(fitted.Pit.Length > 0 && !fitted.Intersects && tight.Points.All(k => k.Radius == 200), "Compact pit fit");
var tiny = new Circuit { Closed = true, Points = new()
    { new(0,0,15), new(42,0,15), new(42,42,15), new(0,42,15) } };
Check(Geometry.Build(tiny) is { Pit.Length: 0, Conflict.Kind: ConflictKind.ShortPit, Intersects:false }, "Infeasible pit must identify the short straight");
Check(TrackEquipment.Markers(tiny,Geometry.Build(tiny)).Length == 0, "No signs on very short straights");
var corridor = new Circuit { Closed = true, Points = new()
    { new(0, 0, 12), new(500, 0, 12), new(500, 30, 12), new(0, 30, 12) } };
Check(Geometry.Build(corridor) is { Intersects: false, PitSide: -1 }, "Automatic side fallback");
corridor.PitSegment = 0;
Check(Geometry.Build(corridor).Conflict is { Kind: ConflictKind.PitLane, First:0, Second:2 }, "Manual pit overlap missed");
corridor.PitSide = -1;
Check(!Geometry.Build(corridor).Intersects, "Clear pit flagged as overlapping");
var split = new Circuit { Closed = true, PitSegment = 1, Points = new()
    { new(40,0,20), new(80,0,20), new(120,0,20), new(160,0,20), new(160,90,20),
      new(120,90,20), new(80,90,20), new(40,90,20), new(0,90,20), new(0,0,20) } };
var joined = Geometry.Build(split);
Check(!joined.Intersects && joined.PitSegment == 1 && joined.Pit.Length > 0, "Split pit straight");
Check(MathF.Abs(joined.StartDistance-52f) < .01f, "Start seam wrap");

var draft = new Circuit();
var hill = new Circuit { Points = new() { new(0,0,20,Elevation: -5), new(100,0,20,Elevation: 5) } };
var ramp = Geometry.Build(hill);
Check(MathF.Abs(Geometry.HeightAt(ramp, 75)-2.5f) < .001f && ramp.Road.All(s => Math.Abs(s.Grade-.1f)<.001f),
    "Constant grade on open ramp");
Check(Geometry.Build(draft).Road.Length == 0, "Empty draft");
draft.Points.Add(new(0, 0, 20));
Check(Geometry.Build(draft).Road.Length == 0, "Single knot");
draft.Points.Add(new(0, 0, 20));
draft.Points.Add(new(100, 0, 20));
draft.Points.Add(new(200, 0, 20));
var line = Geometry.Build(draft);
Check(line.Length == 200f && line.Corners == 0 && line.Pit.Length == 0, "Collinear knots");
CheckSamples(line.Road, draft);
draft.Points.Add(new(0, 0, 20));
Check(Geometry.Build(draft).Intersects, "Reversed straight");

var crossing = new Circuit { Closed = true, Points = new()
    { new(0, 0, 25), new(400, 400, 25), new(400, 0, 25), new(0, 400, 25) } };
Check(Geometry.Build(crossing).Conflict is { Kind:ConflictKind.Overlap } cross &&
    cross.First!=cross.Second && Vector2.Distance(cross.A,cross.B)<crossing.Width, "Both crossing points required");
var folded=new Circuit { Points=[new(0,0,20),new(100,0,20),new(0,8,20)] };
Check(Geometry.Build(folded).Conflict is { Kind:ConflictKind.FoldedCorner, First:1 }, "Missed folded hairpin");
Check(TrackEquipment.Markers(crossing,Geometry.Build(crossing)).Length == 0, "Skip intersecting circuits");
{
    var raised=crossing.Copy();
    void Raise(float height)
    {
        for(int i=0;i<2;i++) raised.Points[i]=raised.Points[i] with {Elevation=height};
    }
    Raise(5.9f);
    Check(Geometry.Build(raised).Intersects,"A low bridge must still block driving");
    Raise(8);
    var flyover=Geometry.Build(raised);
    Check(flyover.HasBridge && flyover.Conflict==null && flyover.Road.Any(p=>p.OnBridge) &&
        flyover.Road.Any(p=>p.UnderBridge),"Elevated figure eight with a separate pit lane");
    raised.PitSegment=0;
    Check(Geometry.Build(raised).Conflict is {Kind:ConflictKind.PitLane},"No pit lane on the crossing");

    // The centre clears the threshold, but rolling the elevated corner
    // lowers one parapet into the space reserved for the lower road.
    var banked=new Circuit { Closed=true,Points=[new(0,120,45,Elevation:6.25f),
        new(200,200,65,Elevation:6.25f),new(400,400,45,Elevation:6.25f),new(400,0,45),new(0,400,45)] };
    Check(Geometry.Build(banked).HasBridge,"Unbanked bridge clearance");
    banked.Points[1]=banked.Points[1] with {Banking=9};
    Check(Geometry.Build(banked).Intersects,"Banking must consume edge clearance");
}

// A chicane remains a regular editable road. The start straight and all
// existing handles retain their identity after the four extra control points.
var incline=new Circuit { Closed=true, PitSegment=2, Points=[
    new(0,0,40), new(500,0,40,Elevation:25), new(500,300,40,Elevation:25), new(0,300,40)] };
var original=Geometry.Build(incline);
int Near(Layout l,float x,float y) => Array.FindIndex(l.Road,p=>Vector2.Distance(p.Position,new(x,y))<1.1f);
Check(Chicane.TryStart(incline,original,Near(original,250,0),out var tool,out _),"Missing chicane straight");
Check(!Chicane.TryStart(incline,original,Near(original,250,300),out _,out var reason) &&
    reason.Contains("Pinned"),"Chicane overwrites pinned pit");
Check(!Chicane.TryStart(tiny,Geometry.Build(tiny),0,out _,out _),"Chicane on short span");
Check(tool.Preview(incline,original,0)==null,"Simple click inserts chicane");
foreach (int sign in new[] {-1,1})
{
    var proposal=tool.Preview(incline,original,sign*36)!;
    var l=Geometry.Build(proposal);
    Check(l.Conflict==null && proposal.Points.Count==8 && incline.Points.Count==4,"Bad chicane proposal");
    Check(l.PitSegment==6 && l.Pit[0].Position==original.Pit[0].Position,"Lost pit identity");
    Check(proposal.Points[2].Y==36*sign && proposal.Points[3].Y==-36*sign,"Wrong chicane direction");
    Check(l.Radii[2]>8 && l.Radii[3]>8 && l.Road.Any(p=>p.Segment==2 && (p.LeftKerb||p.RightKerb)),
        "Missing fitted radius or kerb");
    for(int k=1;k<=4;k++)
    {
        float s=tool.Centre.Distance+proposal.Points[k].X-tool.Centre.Position.X;
        Check(Math.Abs(proposal.Points[k].Elevation-Geometry.HeightAt(original,s))<.001f,"Chicane lost source elevation");
    }
    CheckSamples(l.Road,proposal);
}
Check(Chicane.TryStart(incline,original,Near(original,0,150),out var seam,out _) &&
    Geometry.Build(seam.Preview(incline,original,20)!) is { Conflict:null, PitSegment:2 }, "Chicane across seam");
// Wrapped braking, class and slope on an identical layout. A steady approach
// velocity isolates downhill braking from the power lost climbing the hill.
foreach (var car in new[] {
    (Model:new BrakeModel(96,17.8f,36,9.80665f),Power:745000,Force:13500,Mass:848),
    (Model:new BrakeModel(80,14.8f,6,9.80665f),Power:455000,Force:11100,Mass:1362),
    (Model:new BrakeModel(46,9.1f,0,9.80665f),Power:810000,Force:24000,Mass:5400) })
{
    var linePlan=new RaceLine(incline,original);
    float[] estimate=car.Model.Estimate(original,linePlan.Positions,car.Power,car.Force,car.Mass);
    Check(estimate[0]==estimate[^1] && estimate.All(v=>v>0 && v<=car.Model.TopSpeed),"Unbounded preview speeds");
    Check(BrakeModel.BrakePoint(original,estimate,0)>original.Road.Length/2,"Braking zone lost at seam");
    int apex=Array.FindIndex(original.Road,s=>s.Segment==1);
    // Continue the 5% grade through the turn. Reversing a hilltop
    // also turns an unloading crest into a compression at the apex.
    var ascent=incline.Copy();
    ascent.Points[2]=ascent.Points[2] with {Elevation=40};
    var descent=ascent.Copy();
    for(int k=0;k<descent.Points.Count;k++) descent.Points[k]=descent.Points[k] with {Elevation=-ascent.Points[k].Elevation};
    var downhill=Geometry.Build(descent);
    var up=car.Model.AttackSpeeds(Geometry.Build(ascent),linePlan.Positions);
    var down=car.Model.AttackSpeeds(downhill,linePlan.Positions);
    Check(up[apex-25] > down[apex-25],"Downhill should require earlier braking");
    Check(new RaceLine(incline,original).Sectors.SequenceEqual(linePlan.Sectors),"Estimate changed sector gates");
    Console.WriteLine($"Apex preview, top {car.Model.TopSpeed} m/s · {estimate[apex]*3.6f:F1} km/h");
}

// The local profile update must produce precisely the same heights, tangents,
// pit grades and kerbs as a fresh build, including both sides of the lap seam.
foreach (var source in examples.Append(hill).Append(split))
foreach (bool closed in new[]{true,false})
{
    if (source.Points.Count<3 && closed) continue;
    var c=source.Copy();
    c.Closed=closed;
    var live=Geometry.Build(c);
    var distances=new float[c.Points.Count];
    foreach(var group in live.Road.GroupBy(p=>p.Segment)) distances[group.Key]=group.First().Distance;
    if (!closed) distances[^1]=live.Length;
    for(int k=0;k<c.Points.Count;k++)
    {
        c.Points[k]=c.Points[k] with { Elevation=c.Points[k].Elevation+(k%2==0?4.3f:-2.7f) };
        if(live.HasBridge || live.Conflict is {Kind:ConflictKind.Overlap})
        {
            Check(!Geometry.PreviewHeight(c,live,distances,k),"Crossing needs a fresh clearance check");
            live=Geometry.Build(c);
            continue;
        }
        Check(Geometry.PreviewHeight(c,live,distances,k),"Missing incremental preview");
        var fresh=Geometry.Build(c);
        Check(live.Road.SequenceEqual(fresh.Road) && live.Pit.SequenceEqual(fresh.Pit),
            $"Height preview drift at {source.Name} point {k} closed={closed}");
    }
}

var random = new Random(7331);
for (int i = 0; i < 250; ++i)
{
    var edit = examples[i % examples.Length].Copy();
    int knot = random.Next(edit.Points.Count);
    edit.Points[knot] = new Knot(random.Next(-500, 500), random.Next(-300, 300), random.Next(0, 300));
    edit.Closed = i % 2 == 0;
    var layout = Geometry.Build(edit);
    var boards = TrackEquipment.Markers(edit, layout);
    Check(edit.Closed && !layout.Intersects || boards.Length == 0, "Marker on unfinished layout");
    CheckSamples(layout.Road, edit);
    CheckSamples(layout.Pit, edit);
}

const int iterations = 500;
var timer = Stopwatch.StartNew();
for (int i = 0; i < iterations; ++i) Geometry.Build(examples[0]);
timer.Stop();
Console.WriteLine($"Geometry checks passed. {iterations} default rebuilds averaged " +
    $"{timer.Elapsed.TotalMilliseconds / iterations:F3} ms (CPU geometry only).");
var referenceLayout = Geometry.Build(examples[0]);
timer.Restart();
for (int i = 0; i < 100; ++i) _ = new RaceLine(examples[0], referenceLayout);
timer.Stop();
Console.WriteLine($"100 GT line solves averaged {timer.Elapsed.TotalMilliseconds / 100:F3} ms.");
var longLayout = Geometry.Build(examples[4]);
timer.Restart();
for (int i = 0; i < 25; ++i) _ = new RaceLine(examples[4], longLayout);
timer.Stop();
Console.WriteLine($"25 long-loop GT line solves averaged {timer.Elapsed.TotalMilliseconds / 25:F3} ms.");
