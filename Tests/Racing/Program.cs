using TrackLab;
using V = System.Numerics.Vector2;

if (args is ["--bot-survey", ..]) { BotSurvey.Run(args[1..]); return; }
if (args.Contains("--snetterton")) { SnettertonChecks.Run(); return; }
if (args.Contains("--matched-controls")) { HotLap.CheckMatchedControls(); return; }
if (args.Contains("--wheel-patches")) { HotLap.CheckWheelPatches(); return; }
if (args.Contains("--driving-trace")) { DrivingTraceChecks.Run(); return; }
if (args.Contains("--weather-matrix")) { WeatherChecks.Matrix(); return; }
if (args.Contains("--weather")) { WeatherChecks.Run(); return; }
if (args.Contains("--signals")) { SignalChecks.Run(); return; }
if (args.Contains("--damage")) { MechanicalChecks.Run(); return; }
if (args.Contains("--barriers")) { BarrierChecks.Run(true); return; }
if (args.Contains("--cup-classes")) { CupClassChecks.Run(); return; }
if (args.Contains("--pit-bays")) { PitChecks.Run(); return; }
if (args.Contains("--banks")) { BankChecks.Run(); return; }
if (args.Contains("--oval-lines")) { OvalLineChecks.Run(); return; }
if (args.Contains("--practice")) { PracticeChecks.Run(); return; }
if (args.Contains("--teaching-trials")) { TeachingChecks.Trials(); return; }
if (args.Contains("--teaching")) { TeachingChecks.Run(); TeachingChecks.Trials(); return; }
if (args.Contains("--wet-lines")) { WetLineChecks.Run(); return; }
if (args.Contains("--timing")) { SectorChecks.Run(); GhostChecks.Run(); return; }
if (args.Contains("--aero-matrix")) { AeroChecks.Run(); return; }
if (args.Contains("--pad-grip")) { PadSteeringChecks.Run(); PadGripChecks.Run(); return; }
if (args.Contains("--corner-matrix")) { PracticeChecks.Matrix(); return; }

if (args.Contains("--thermal-matrix"))
{
    ThermalMatrix.Run();
    return;
}

const float dt = 1f / 120f;
int failures = 0;
var compact = new Circuit
{
    Name = "Compact loop",
    Closed = true,
    Width = 12,
    Points = [new(0, 0, 22), new(108, 0, 22), new(108, -78, 22), new(0, -78, 22)]
};
foreach (var track in Examples.All().Concat(Heathrow.Create()).Concat(Antwerp.Create()).Concat(Snetterton.Create()).Append(Kyalami.Create()).Append(compact))
{
    var layout = Geometry.Build(track);
    var line = new RaceLine(track, layout);
    foreach (var car in Enum.GetValues<CarClass>())
    foreach (var plan in Enum.GetValues<RunPlan>())
    {
        Check(Vehicle.CanLaunch(layout, car, plan), $"{track.Name} permits {car} {plan} launch");
        var lap = new HotLap(track, layout, line, car, plan);
        Check(lap.Phase == "PIT BOX" && lap.Surface == Surface.Pit && lap.Speed == 0, "Start in box");
        int off = 0;
        bool service = false;
        float max = 0;
        int timeout = 120 * (int)(250 + layout.Length * .20f);
        for (int tick = 0; tick < timeout; ++tick)
        {
            lap.Step(dt, 0, 0, 0);
            max = Math.Max(max, lap.Speed);
            if (lap.Surface is Surface.Grass or Surface.Gravel) ++off;
            if (lap.Lap == (plan==RunPlan.Push ? 2 : 3) && !lap.PitRequested) lap.RequestPit();
            if (lap.Phase == "SERVICE") service = true;
            if (service && lap.Phase == "OUT LAP") break;
            if (lap.Lap > 4) break;
        }
        Console.WriteLine($"{track.Name} {car} {plan} top {max*3.6f:F0} km/h  lap {lap.LastLap:F2}s  off {off}  service {service}  phase {lap.Phase}  p {lap.Progress:F0}");
        if (lap.LastLap <= 0 || !service || off > 0) { ++failures; continue; }
        Check(lap.LastSectors.All(t => t > 0) && Math.Abs(lap.LastSectors.Sum() - lap.LastLap) < .001f, "Sector sum");
        Check(lap.BestLap == lap.LastLap && lap.LastSectors.SequenceEqual(lap.BestSectors), "First timed lap");
        Check(lap.Learned > .45f && lap.Wear < .001f, "Learned through service and changed tyres");
        var next = new HotLap(track, layout, line, car, plan);
        next.LoadLearning(lap.ExportLearning());
        Check(next.Learned == lap.Learned && next.ExportLearning().SequenceEqual(lap.ExportLearning()), "Session memory");
    }
}
Check(failures == 0, $"{failures} session(s) failed");

// Check the setup verdict against the actual first physics step at full
// throttle, including a slope where the truck runs out of rear grip.
void CheckLaunch(float rise, CarClass car, RunPlan plan, bool expected)
{
    var track = new Circuit
    {
        Closed = true, Width = 16, PitSegment = 0,
        Points = [new(0, 0, 20), new(140, 0, 20, Elevation: rise),
            new(140, 75, 20, Elevation: rise), new(0, 75, 20)]
    };
    var layout = Geometry.Build(track);
    Check(!layout.Intersects && layout.Pit.Length > 1, "Valid uphill box");
    bool launch = Vehicle.CanLaunch(layout, car, plan);
    var line = new RaceLine(track, layout);
    foreach (bool auto in new[] { false, true })
    {
        var lap = new HotLap(track, layout, line, car, plan) { AutoDrive = auto };
        for (int tick = 0; tick < 250 && lap.Phase == "PIT BOX"; ++tick)
            lap.Step(dt, 0, 1, 0);
        Check(lap.Phase == "OUT LAP" && launch == expected && launch == (lap.Speed > 0),
            $"Launch {car} {plan} AI={auto}, rise={rise}, grade={lap.Grade:P2}, speed={lap.Speed}, allowed={launch}");
    }
}
CheckLaunch(50, CarClass.Truck, RunPlan.Push, false);
CheckLaunch(50, CarClass.GT, RunPlan.Push, true);
CheckLaunch(44, CarClass.Truck, RunPlan.LongRun, false);
CheckLaunch(44, CarClass.Truck, RunPlan.Push, false);
CheckLaunch(44, CarClass.Truck, RunPlan.Qualifying, false);
CheckLaunch(25, CarClass.Truck, RunPlan.Push, true);
CheckLaunch(25, CarClass.Truck, RunPlan.Qualifying, true);
CheckLaunch(125, CarClass.Formula, RunPlan.Qualifying, false);
CheckLaunch(-50, CarClass.Truck, RunPlan.LongRun, true);
Check(!Vehicle.CanLaunch(new Layout(), CarClass.GT, RunPlan.Push), "No pit box");
Console.WriteLine("Pit launch checks matched manual and automatic starts across grades and fuel loads.");

var example = Examples.All()[0];
var course = Geometry.Build(example);
var reference = new RaceLine(example, course);

// Match the exact same car and controls on opposite gradients.
HotLap OnGradient(float rise)
{
    var track = example.Copy();
    int next = (course.PitSegment + 1) % track.Points.Count;
    track.Points[next] = track.Points[next] with { Elevation = rise };
    var layout = Geometry.Build(track);
    var lap = new HotLap(track, layout, new RaceLine(track, layout), CarClass.GT, RunPlan.Push) { AutoDrive = false };
    for (int i = 0; i < 120; i++) lap.Step(dt, 0, 1, 0);
    return lap;
}
var uphill = OnGradient(45);
var downhill = OnGradient(-45);
Check(uphill.Grade > 0 && downhill.Grade < 0 && downhill.Speed - uphill.Speed > 1, "Gravity changes acceleration");
for (int i = 0; i < 35; i++)
{
    uphill.Step(dt, 0, 0, 1);
    downhill.Step(dt, 0, 0, 1);
}
Check(downhill.Speed - uphill.Speed > 2, "Downhill stopping distance");

var driver = new HotLap(example, course, reference, CarClass.GT, RunPlan.LongRun) { AutoDrive = false };
var box = driver.Position;
for (int i = 0; i < 360; i++) driver.Step(dt, 0, 0, 0);
Check(driver.Position == box, "Manual launch waits in box");
for (int i = 0; i < 240; i++) driver.Step(dt, 0, 1, 0);
Check(driver.Speed > 10 && driver.Speed < 16.7f && driver.Gear == 1, "Manual throttle and pit speed limiter");
for (int i = 0; i < 420; i++) driver.Step(dt, 0, 0, 1);
Check(driver.Gear == -1 && driver.Speed > 0, "Manual brake and reverse");
driver.ResetCar();
Check(driver.Position == box && driver.Speed == 0 && !driver.AutoDrive, "Reset to box");
driver.AutoDrive = true;
for (int i = 0; i < 120 * 60 && driver.Surface == Surface.Pit; i++) driver.Step(dt, 0, 0, 0);
driver.AutoDrive = false;
var forward = driver.Forward;
for (int i = 0; i < 480 && driver.Surface != Surface.Grass; i++) driver.Step(dt, 1, .6f, 0);
Check(driver.Surface == Surface.Grass && forward != driver.Forward && !driver.LapValid, "Manual excursion");
driver.AutoDrive = true;
for (int i = 0; i < 120 * 200 && driver.Lap == 0; ++i) driver.Step(dt, 0, 0, 0);
Check(driver.Lap == 1 && driver.LapValid, "AI recovery after a manual excursion");

var surfaceMap = new SurfaceMap(example, course);
var surfaces = new HashSet<Surface> { surfaceMap.At(box) };
for (int i = 0; i < course.Road.Length && surfaces.Count < 6; i += 8)
{
    var sample = course.Road[i];
    foreach (var offset in new[] { 0, example.Width * .5f - .4f, example.Width * .5f + 1, 20, 42 })
        surfaces.Add(surfaceMap.At(sample.Position + SurfaceMap.Right(sample.Tangent) * offset));
}
Check(surfaces.Count == 6, "All six surface types are reachable on the example track");

var forest = example.Copy();
forest.Forest = true;
var barriers = new SurfaceMap(forest, course);
var clearance = new ClearanceMap();
clearance.Build(course, example.Width / 2, true);
bool railHit = false, tyreHit = false;
for (int i = 0; i + 1 < course.Road.Length && !(railHit && tyreHit); ++i)
{
    var segment = course.Road[i];
    bool rail = clearance.Guardrail(i, 1);
    float stop = clearance.Gravel(i, 1).stop;
    if (!rail && Math.Min(stop, clearance.Gravel(i + 1, 1).stop) <= example.Width / 2 + 8.5f) continue;
    float edge = rail ? example.Width / 2 + 8 : stop + 2;
    V normal = SurfaceMap.Right(segment.Tangent);
    V next = segment.Position + normal * (edge - .7f);
    var impact = barriers.Collision(next - normal * .6f, next, new Contact(i, 0, segment.Distance, edge - .7f, segment.Tangent), 1);
    if (V.Dot(impact, normal) < .29f) continue;
    if (rail) railHit = true;
    else tyreHit = true;
}
Check(railHit && tyreHit, "Guardrails and gravel barriers have collision");

foreach(var city in Antwerp.Create())
{
    var route=Geometry.Build(city);
    var rural=city.Copy();
    rural.VenueId=rural.VenueName=null;
    Check(LapRecords.Key(rural,route,CarClass.GT)!=LapRecords.Key(city,route,CarClass.GT),"Street rules isolate records and lessons");
    var wall=new ClearanceMap();
    wall.Build(route,city.Width/2,street:true);
    var asphalt=new SurfaceMap(city,route);
    int impacts=0;
    for(int i=1;i<route.Road.Length-1;i+=11)
    {
        if(!wall.Guardrail(i,1)) continue;
        var point=route.Road[i];
        var outward=SurfaceMap.Right(point.Tangent);
        float offset=city.Width/2+wall.WallGap-.7f;
        V next=point.Position+outward*offset;
        var contact=new Contact(i,0,point.Distance,offset,point.Tangent);
        Check(V.Dot(asphalt.Collision(next-outward*.6f,next,contact,1),outward)>.28f,"Street barrier matches mesh");
        Check(wall.Gravel(i,1).stop==0,"Street pavement has no gravel bed");
        impacts++;
    }
    Check(impacts>20 && wall.WallGap>TrackEquipment.Verge+DistanceBoard.HalfWidth,"Street boards clear of barriers");
}

var stint = new HotLap(example, course, reference, CarClass.Formula, RunPlan.Qualifying);
float first = 0;
int coolingTicks = 0, longestCooling = 0;
for (int i = 0; i < 120 * 850 && stint.Lap < 8; ++i)
{
    stint.Step(dt, 0, 0, 0);
    if (stint.Lap == 3) first = stint.LastLap;
    coolingTicks = stint.ManagingHeat ? coolingTicks + 1 : 0;
    longestCooling = Math.Max(longestCooling, coolingTicks);
    Check(stint.LapValid, "No invalid laps in a full stint");
}
Check(first > 0 && stint.Lap == 8 && stint.BestLap <= first && stint.Learned > .99f, "Full stint progress");
Check(longestCooling == 0, "Formula driver completes clean qualifying stint without overheating");
// Cooling and tyre wear can cost more than the learned gain. Repeat the first
// flying lap on fresh tyres, carrying over only the eight laps of experience.
var returning = new HotLap(example, course, reference, CarClass.Formula, RunPlan.Qualifying);
returning.LoadLearning(stint.ExportLearning());
for (int i = 0; i < 120 * 500 && returning.Lap < 3; ++i) returning.Step(dt, 0, 0, 0);
Check(returning.LastCrossingTimed && returning.LastLap < first, $"Driver learns across laps ({first:F2} to {returning.LastLap:F2})");
SectorChecks.Run();
Console.WriteLine($"Manual inputs, recovery, surfaces and stint passed. First lap {first:F2}s, " +
    $"returning {returning.LastLap:F2}s, longest thermal response {longestCooling * dt:F1}s.");

DriverChecks.Run();
CupClassChecks.Run();
TyreChecks.Run();
DynamicsChecks.Run();
PadSteeringChecks.Run();
PadGripChecks.Run();
TeachingChecks.Run();
SignalChecks.Run();
BarrierChecks.Run();
LearningChecks.Run();
FeedbackChecks.Run();
PracticeChecks.Run();
MechanicalChecks.Run();
GhostChecks.Run();
WeatherChecks.Run();
PitChecks.Run();
BankChecks.Run();
OvalLineChecks.Run();

static void Check(bool success, string scenario)
{
    if (!success) throw new Exception(scenario);
}
