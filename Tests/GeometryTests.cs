using System.Diagnostics;
using System.Numerics;
using TrackLab;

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
Check(examples.Length >= 6, "Missing presets");
Check(examples.Any(c => c.Forest && Geometry.Build(c).Length is > 5000 and < 5300), "Missing GP layout");
Check(examples.Any(c => c.Name == "Spa-Francorchamps"), "Missing Spa");
Check(examples.Any(c => c.Name == "Circuit Zolder"), "Missing Zolder");
foreach (var circuit in examples)
{
    var layout = Geometry.Build(circuit);
    Console.WriteLine($"{circuit.Name}  {layout.Length:F1} m, {layout.Corners} bends, " +
        $"{layout.Road.Length} samples, {layout.Pit.LastOrDefault().Distance:F1} m pit, " +
        $"span {layout.PitSegment}, start {layout.StartDistance:F1} m");
    CheckSamples(layout.Road, circuit);
    CheckSamples(layout.Pit, circuit);
    Check(!layout.Intersects, "Overlap on " + circuit.Name);
    var boards = TrackEquipment.Markers(circuit, layout);
    Console.WriteLine($"Boards 300/200/100 m: {boards.Count(b => b.Metres == 300)}/" +
        $"{boards.Count(b => b.Metres == 200)}/{boards.Count(b => b.Metres == 100)}");
    Check(boards.Length > 0, "No distance boards for " + circuit.Name);
    Check(boards.SequenceEqual(TrackEquipment.Markers(circuit, layout)), "Placement must be deterministic");
    var gantry = TrackEquipment.Gantry(layout);
    Check(Vector2.Dot(gantry.Tangent, layout.Pit[0].Tangent) > .9999f &&
        Math.Abs(gantry.Height - Geometry.HeightAt(layout,gantry.Distance)) < .001f, "Gantry alignment");
    foreach (var b in boards)
    {
        Check(b.Metres is 100 or 200 or 300 && b.Side is -1 or 1, "Invalid marker");
        Check(b.Distance >= 0 && b.Distance < layout.Length, "Unwrapped board distance");
        Check(layout.Pit.All(p => Vector2.Distance(p.Position, b.Position) > 8), "Marker intrudes on pit lane");
        Check(layout.Road.All(p => Vector2.Distance(p.Position, b.Position) > circuit.Width/2 + 3.5f),
            "Marker intrudes on another road");
    }
    Check(layout.Corners == (circuit.Name == "Circuit Zolder" ? 16 : circuit.Points.Count), "Unexpected number of bends");
    float relief = layout.Road.Max(p => p.Height) - layout.Road.Min(p => p.Height);
    float steepest = layout.Road.Max(p => MathF.Abs(p.Grade));
    Console.WriteLine($"Elevation range {relief:F1} m, peak grade {steepest:P1}");
    Check(steepest < .21f, "Excessive gradient");
    if (circuit.Name == "Spa-Francorchamps")
        Check(Math.Abs(layout.Length-7004) < 1 && relief == 97 && steepest > .12f, "Spa dimensions");
    if (circuit.Name == "Circuit Zolder")
        Check(Math.Abs(layout.Length-4011) < 1 && relief == 13.5f && steepest > .04f, "Zolder dimensions");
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
Check(braking.Select(b => b.Metres).SequenceEqual(new[] {300, 200, 100}), "Full braking sequence");
foreach (var sign in braking)
    Check(sign.Side == -1 && Math.Abs(sign.Position.X - (460 - sign.Metres)) < .001f,
        "Sign not measured from fitted corner entry");
Check(signs.Where(s => s.Corner == 0).All(s => s.Distance > lap.Length - 260),
    "Braking approach through road seam");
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
Check(Geometry.Build(tiny).Pit.Length == 0, "Infeasible pit created");
Check(TrackEquipment.Markers(tiny,Geometry.Build(tiny)).Length == 0, "No signs on very short straights");
var corridor = new Circuit { Closed = true, Points = new()
    { new(0, 0, 12), new(500, 0, 12), new(500, 30, 12), new(0, 30, 12) } };
Check(Geometry.Build(corridor) is { Intersects: false, PitSide: -1 }, "Automatic side fallback");
corridor.PitSegment = 0;
Check(Geometry.Build(corridor).Intersects, "Manual pit overlap missed");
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
Check(Geometry.Build(crossing).Intersects, "Crossing went undetected");
Check(TrackEquipment.Markers(crossing,Geometry.Build(crossing)).Length == 0, "Skip intersecting circuits");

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
