using TrackLab;

var temp = Directory.CreateTempSubdirectory("tracklab-storage-");
try
{
    var root = temp.FullName;
    var store = new ProjectStore(root);
    Check(store.ListNames().Length == 0 && store.LoadSession() is null, "First launch");

    var c = Examples.All()[0];
    c.Name = "../Café/CON:*?";
    c.AutoKerbs = false;
    c.PitSide = -1;
    c.PitSegment = 2;
    c.Points[0] = c.Points[0] with { Kerb = KerbMode.Both, Radius = 10.25f, Elevation = 80.5f };
    store.Save(c);
    var loaded = store.Load("  ../cafe\u0301/con:*?  ");
    Check(loaded is { Closed: true, AutoKerbs: false, PitSide: -1, PitSegment: 2 } &&
        loaded.Points.SequenceEqual(c.Points), "Named round trip and Unicode lookup");
    var path = Directory.GetFiles(Path.Combine(root, "circuits"), "*.json").Single();
    var json = File.ReadAllText(path);
    Check(json.Contains("\"both\"") && !json.Contains("position"), "Human-readable kerbs, no derived data");

    var draft = new Circuit { Name = "" };
    Check(store.SaveSession(draft) && store.LoadSession()?.Points.Count == 0, "Empty layout");
    draft.Points.Add(new(10, -5, 0));
    Check(store.SaveSession(draft) && store.LoadSession()?.Points.Count == 1, "Open layout");
    Check(store.Load(c.Name)?.Closed == true, "Session separate from library");
    c.Width = 22;
    store.Save(c);
    c.Width = 23;
    store.Save(c);
    Check(store.Load(c.Name)?.Width == 23 && store.ListNames().Length == 1, "Overwrite named layout");
    File.WriteAllText(path, "{");
    Check(store.Load(c.Name)?.Width == 22, "Recover previous save from backup");
    File.Delete(path + ".bak");
    var legacy = System.Text.Json.Nodes.JsonNode.Parse(json)!;
    var oldTrack = legacy["circuit"]!.AsObject();
    oldTrack.Remove("forest");
    foreach (var point in oldTrack["points"]!.AsArray()) point!.AsObject().Remove("elevation");
    File.WriteAllText(path, legacy.ToJsonString());
    Check(store.Load(c.Name) is { Forest: false } restored && restored.Points.All(k => k.Elevation == 0),
        "Earlier v1 documents use flat terrain with the original scenery");
    File.WriteAllText(path, json.Replace("\"version\": 1", "\"version\": 2"));
    Check(store.Load(c.Name) is null && store.ListNames().Length == 0, "Skip incompatible format");
    File.WriteAllText(path, json.Replace("\"both\"", "\"bad\""));
    Check(store.Load(c.Name) is null, "Reject unknown kerbs");
    File.WriteAllText(path, json.Replace("\"closed\": true,", ""));
    Check(store.Load(c.Name) is null, "Reject incomplete documents");
    File.WriteAllText(path, new string(' ', 1024 * 1024 + 1));
    Check(store.Load(c.Name) is null, "Reject oversized document");

    store.Save(c);
    c.Points[0] = new(float.NaN, 0, 0);
    ExpectSaveFailure(store, c);
    Check(!store.SaveSession(c) && store.LoadSession()?.Points.Count == 1, "Invalid autosave leaves previous session");
    Check(store.Load(c.Name)?.Width == 23, "Invalid explicit save leaves previous document");
    Check(!Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "No scratch files left");
    var blocked = new ProjectStore(path); // A file cannot contain a directory.
    blocked.Log("Read-only profile");
    Check(!blocked.SaveSession(draft) && blocked.LoadSession() is null, "Autosave handles inaccessible directory");
    ExpectSaveFailure(blocked, new Circuit());
    string log = Path.Combine(root, "tracklab.log");
    File.WriteAllText(log, new string('z', 256 * 1024));
    store.Log("one\ntwo");
    Check(File.Exists(log + ".1") && File.ReadAllLines(log).Single().EndsWith("one two"), "Bounded, single-line log");

    var history = new History();
    history.Push(draft);
    draft.Points.Clear();
    var old = history.Undo(draft);
    Check(old.Points.Count == 1 && history.CanRedo && !history.CanUndo, "Undo independent snapshot");
    draft.Points.Add(new(5, 4, 3));
    var next = history.Redo(old);
    Check(next.Points.Count == 0 && !history.CanRedo && history.CanUndo, "Redo independent snapshot");
    history.Push(history.Undo(next));
    Check(!history.CanRedo, "New edit discards redo");
    for (int i = 0; i < 140; ++i) history.Push(new Circuit { Name = i.ToString() });
    for (int i = 139; i >= 12; --i) Check(history.Undo(draft).Name == i.ToString(), "History order");
    Check(!history.CanUndo, "History capacity");
    history.Clear();
    Check(!history.CanUndo && !history.CanRedo && history.Undo(draft) == draft, "Clear");
    TestGarage(Path.Combine(root, "paint"));
    Console.WriteLine("Project storage, recovery, logging, history and garage tests passed.");
}
finally { temp.Delete(recursive: true); }

static void TestGarage(string directory)
{
    var garage = new Garage(directory);
    var defaults = new string[3, 6, 3];
    var palettes = new HashSet<string>();
    for (int car = 0; car < 3; car++)
    {
        Check(garage.Variant(car) == 0 && garage.Pattern(car) == 0, "Default model and pattern");
        for (int pattern = 0; pattern < 6; pattern++)
        {
            garage.SelectPattern(car, pattern);
            var colours = Enumerable.Range(0, 3).Select(ch => garage.Colour(car, ch)).ToArray();
            Check(colours.Distinct().Count() == 3 && palettes.Add(string.Concat(colours)), "Distinct default palettes");
            for (int channel = 0; channel < 3; channel++)
            {
                string rgb = colours[channel];
                Check(rgb.Length == 6 && rgb.All(char.IsAsciiHexDigit) && rgb == rgb.ToLowerInvariant(), "RGB hex format");
                defaults[car, pattern, channel] = rgb;
            }
        }
    }

    static string Custom(int car, int model, int pattern, int channel) => $"ab{car}{model}{pattern}{channel}";
    for (int car = 0; car < 3; car++)
    {
        for (int model = 0; model < 3; model++)
        for (int pattern = 0; pattern < 6; pattern++)
        {
            garage.SelectVariant(car, model);
            garage.SelectPattern(car, pattern);
            for (int channel = 0; channel < 3; channel++)
            {
                Check(garage.Colour(car, channel) == defaults[car, pattern, channel], "New combination starts untouched");
                garage.Paint(car, channel, Custom(car, model, pattern, channel).ToUpperInvariant());
            }
        }
        garage.SelectVariant(car, car);
        garage.SelectPattern(car, car + 2);
    }
    Check(garage.Save(), "Save into a new profile");
    garage = new Garage(directory);
    for (int car = 0; car < 3; car++)
        Check(garage.Variant(car) == car && garage.Pattern(car) == car + 2, "Last choice per class");
    garage.Reset(1);
    garage.Paint(2, 0, "#ffeedd");
    garage.Paint(2, 0, "hello!");
    Check(garage.Save(), "Overwrite garage");
    garage = new Garage(directory);
    for (int car = 0; car < 3; car++)
    for (int model = 0; model < 3; model++)
    for (int pattern = 0; pattern < 6; pattern++)
    {
        garage.SelectVariant(car, model);
        garage.SelectPattern(car, pattern);
        for (int channel = 0; channel < 3; channel++)
        {
            var expected = (car, model, pattern) == (1, 1, 3)
                ? defaults[car, pattern, channel] : Custom(car, model, pattern, channel);
            Check(garage.Colour(car, channel) == expected, "Independent liveries and scoped reset");
        }
    }
    var path = Path.Combine(directory, "garage.json");
    Check(!new Garage(path).Save(), "Inaccessible garage directory");
    var data = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
    data["Variants"]![0] = -1;
    data["Patterns"]![0] = 6;
    data["Paint"]![0] = "zzzzzz";
    File.WriteAllText(path, data.ToJsonString());
    garage = new Garage(directory);
    Check(garage.Colour(0, 0) == defaults[0, 0, 0] && garage.Colour(0, 1) == Custom(0, 0, 0, 1),
        "Invalid fields leave valid choices intact");
    foreach (string damaged in new[] { "{", "null", """{"Version":1,"Variants":[]}""", new string('x', 20_000) })
    {
        File.WriteAllText(path, damaged);
        Check(new Garage(directory).Colour(0, 0) == defaults[0, 0, 0], "Unreadable garage falls back to original paint");
    }
}

static void ExpectSaveFailure(ProjectStore store, Circuit c)
{
    try { store.Save(c); }
    catch (IOException) { return; }
    throw new Exception("Save must throw IOException");
}

static void Check(bool success, string scenario)
{
    if (!success) throw new Exception(scenario);
}
