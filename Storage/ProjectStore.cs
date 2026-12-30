using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace TrackLab;

/// <summary>Portable, versioned circuit files and a separate working copy.</summary>
public sealed class ProjectStore(string directory, RunLog? runs = null)
{
    public const int EditorNameLimit = 62;
    public const int RevisionLimit = 24;
    private const int Version = 1;
    private const int MaxFileBytes = 1024 * 1024;
    private const int MaxLogBytes = 256 * 1024;
    private static readonly object LogLock = new();
    private static readonly Circuit[] PavedTemplates = Examples.All().Where(c=>c.VenuePaving!=RoadFinish.Auto).ToArray();
    private static readonly JsonSerializerOptions Json = CreateOptions();
    private static readonly JsonSerializerOptions PortableJson = new(Json)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    private sealed record Project(int Version, Circuit Circuit);

    private string Circuits => Path.Combine(directory, "circuits");
    private string Session => Path.Combine(directory, "session.json");
    private string Revisions => Path.Combine(directory, "revisions");

    public Circuit? LoadSession() => Read(Session, session: true);

    public bool SaveSession(Circuit c, bool measure = false)
    {
        try
        {
            var elapsed = Write(Session, c, session: true);
            long start = Stopwatch.GetTimestamp();
            try { KeepRevision(c); }
            catch (Exception ex) when (IsFileError(ex))
            {
                Log("Autosaved, but could not keep a revision.", "warning");
            }
            double revisionMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            double totalMs = elapsed.Serialize + elapsed.Flush + elapsed.Replace + revisionMs;
            if (measure || totalMs >= 25.0) runs?.Write("frame-time", FormattableString.Invariant(
                $"autosave serializeMs={elapsed.Serialize:F2} flushMs={elapsed.Flush:F2} replaceMs={elapsed.Replace:F2} revisionMs={revisionMs:F2}"));
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            Log($"Autosave failed: {ex.Message}", "error");
            return false;
        }
    }

    /// <summary>A portable file contains one circuit, in the same versioned
    /// format as a named save. Never copy a profile or resolve a backup.</summary>
    public static void ExportCircuit(Circuit source, string destination)
    {
        if (!Path.GetExtension(destination).Equals(".tracklab", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use a .tracklab filename.");
        var copy = source.Copy();
        if (copy.Name == "") copy.Name = "Untitled";
        Write(Path.GetFullPath(destination), copy, replace:false);
    }

    public static Circuit PreviewImport(string source)
    {
        try { return ReadDocument(source, session:false, portable:true); }
        catch (Exception ex) when (IsFileError(ex))
        {
            throw new InvalidDataException("Choose a valid TrackLab circuit of at most 1 MiB.", ex);
        }
    }

    public sealed record Revision(DateTime SavedUtc, Circuit Circuit);

    // Recent edits stay granular. Reserve eight slots for the newest save
    // from each preceding day so a busy evening cannot erase yesterday's work.
    private IEnumerable<(string path, DateTime utc, bool named)> RevisionFiles()
    {
        if (!Directory.Exists(Revisions)) yield break;
        foreach (var path in Directory.EnumerateFiles(Revisions, "*.json").OrderDescending(StringComparer.Ordinal))
        {
            string id = Path.GetFileNameWithoutExtension(path);
            if (id.Length != 21 || id[19] != '-' || id[20] is not ('n' or 'd') ||
                !long.TryParse(id.AsSpan(0,19), NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) ||
                ticks >= DateTime.MaxValue.Ticks) continue;
            yield return (path, new DateTime(ticks, DateTimeKind.Utc), id[20] == 'n');
        }
    }

    private void KeepRevision(Circuit c)
    {
        if (c.Points.Count == 0) return;
        Directory.CreateDirectory(Revisions);
        var files = RevisionFiles().ToArray();
        bool named = c.Name.Length != 0 && File.Exists(Path.Combine(Circuits, FileName(c.Name)));
        if (files.Length != 0 && files[0].named == named && new FileInfo(files[0].path).Length <= MaxFileBytes &&
            File.ReadAllBytes(Session).AsSpan().SequenceEqual(File.ReadAllBytes(files[0].path))) return;
        long ticks = Math.Max(DateTime.UtcNow.Ticks, files.Length == 0 ? 0 : files[0].utc.Ticks+1);
        string id = ticks.ToString("D19", CultureInfo.InvariantCulture) + (named ? "-n.json" : "-d.json");
        File.Copy(Session, Path.Combine(Revisions,id));
        if (files.Length < RevisionLimit) return;
        var days = new HashSet<DateTime> { DateTime.UtcNow.Date };
        int kept=1;
        foreach (var file in files)
        {
            if (kept < RevisionLimit-8 || kept < RevisionLimit && days.Add(file.utc.Date))
            {
                days.Add(file.utc.Date);
                ++kept;
            }
            else File.Delete(file.path);
        }
    }

    /// <summary>Newest first. Never recreate the primary file of a removed
    /// library circuit. A damaged snapshot does not hide the preceding ones.</summary>
    public Revision[] ListRevisions()
    {
        var result = new List<Revision>();
        try
        {
            foreach (var file in RevisionFiles().Take(RevisionLimit))
            {
                try
                {
                    var c = ReadDocument(file.path, session:true);
                    if (file.named && !File.Exists(Path.Combine(Circuits, FileName(c.Name)))) continue;
                    result.Add(new Revision(file.utc, c));
                }
                catch (Exception ex) when (IsFileError(ex)) { Log("Skipped an unreadable autosave.", "warning"); }
            }
        }
        catch (Exception ex) when (IsFileError(ex)) { Log("Could not read autosave history.", "warning"); }
        return result.ToArray();
    }

    public string[] ListNames() => Library().Select(c=>c.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    // A pre-venue design can be the source of a new route without rewriting
    // its original file. The same canonical key is used on Windows and macOS.
    public static string VenueKey(Circuit c) => c.VenueId ?? "local-" + FileName(c.Name)[..64];

    public static Circuit NewLayout(Circuit source)
    {
        if (!ValidName(source.Name) || source.PrivatePreview)
            throw new InvalidDataException("Save a named circuit before adding layouts.");
        var variant=source.Copy();
        variant.VenueId=VenueKey(source);
        variant.VenueName=source.VenueName ?? source.Name;
        return variant;
    }

    public Circuit[] LayoutsAt(Circuit source)
    {
        string key=VenueKey(source);
        return Library().Where(c=>VenueKey(c)==key).OrderBy(c=>c.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal List<Circuit> Library()
    {
        var entries = new List<Circuit>();
        if (!Directory.Exists(Circuits)) return entries;
        try
        {
            // Removing a named save outside the editor must keep it out of the
            // library even if a backup survives. Only list primary files.
            foreach (var path in Directory.EnumerateFiles(Circuits, "*.json"))
                if (Read(path) is { } c) entries.Add(c);
        }
        catch (Exception ex) when (IsFileError(ex)) { Log($"Library error: {ex.Message}", "error"); }
        return entries;
    }

    public Circuit? Load(string name) => ValidName(name) ? Read(Path.Combine(Circuits, FileName(name))) : null;

    // The editor reserves the built-in names and its current working title.
    // Check filenames too, so unreadable projects and backups are protected.
    private bool CopyNameTaken(string name, string source, string[] reserved)
    {
        string key = FileName(name);
        string path = Path.Combine(Circuits, key);
        return key == FileName(source) || reserved.Any(other => FileName(other) == key) ||
            File.Exists(path) || File.Exists(path + ".bak");
    }

    public string SuggestCopyName(string source, params string[] reserved)
    {
        string stem = Regex.Replace(source.Trim().Normalize(), @" copy(?: [0-9]+)?$", "",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return SuggestName(source,stem," copy",reserved);
    }

    public string SuggestLayoutName(Circuit source, params string[] reserved) =>
        SuggestName(source.Name,source.VenueName??source.Name," layout",reserved);

    private string SuggestName(string source,string stem,string suffixBase,string[] reserved)
    {
        if (stem.Length == 0) stem = "Untitled";
        for (int i = 1; ; i++)
        {
            string suffix = i == 1 ? suffixBase : $"{suffixBase} {i}";
            int length = Math.Min(stem.Length, EditorNameLimit - suffix.Length);
            if (char.IsHighSurrogate(stem[length - 1])) length--;
            string candidate = stem[..length].TrimEnd() + suffix;
            if (!CopyNameTaken(candidate, source, reserved)) return candidate;
        }
    }

    /// <summary>Save an independent design. A name conflict returns null, never a replacement.</summary>
    public Circuit? SaveCopy(Circuit source, string name, params string[] reserved)
    {
        try
        {
            name = name.Trim().Normalize();
            if (!ValidName(name)) throw new InvalidDataException("Enter a name of 1–128 characters.");
            if (CopyNameTaken(name, source.Name, reserved)) return null;
            var copy = source.Copy();
            copy.Name = name;
            string path = Path.Combine(Circuits, FileName(name));
            // A second instance can claim the suggestion after the dialog opens.
            try { Write(path, copy, replace: false); }
            catch (IOException) when (File.Exists(path)) { return null; }
            Log("Circuit copied", "design");
            return copy;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            Log($"Copy failed: {ex.Message}", "error");
            throw new IOException(ex.Message, ex);
        }
    }

    /// <summary>Throws IOException on failure so the editor can keep the document dirty.</summary>
    public void Save(Circuit c)
    {
        try
        {
            if (!ValidName(c.Name)) throw new InvalidDataException("Enter a name of 1–128 characters.");
            Write(Path.Combine(Circuits, FileName(c.Name)), c);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            Log($"Save failed: {ex.Message}", "error");
            throw new IOException(ex.Message, ex);
        }
    }

    private static bool ValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128 && !name.Any(char.IsControl);

    // User input never becomes a path component. Windows and macOS use the same key.
    private static string FileName(string name)
    {
        string key = name.Trim().Normalize().ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".json";
    }

    private static (double Serialize, double Flush, double Replace) Write(string path, Circuit c, bool session = false, bool replace = true)
    {
        Validate(c, session);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // CreateNew makes an exclusive claim on a copy's final name. A check
        // followed by File.Move is not race-free on every target filesystem.
        string output = replace ? path + "." + Guid.NewGuid().ToString("N") + ".tmp" : path;
        var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            long start = Stopwatch.GetTimestamp(), serialized, flushed;
            using (stream)
            {
                JsonSerializer.Serialize(stream, new Project(Version, c), Json);
                serialized = Stopwatch.GetTimestamp();
                stream.Flush(flushToDisk: true);
                flushed = Stopwatch.GetTimestamp();
            }
            if (replace)
            {
                if (File.Exists(path)) File.Replace(output, path, path + ".bak");
                else File.Move(output, path);
            }
            return (Stopwatch.GetElapsedTime(start, serialized).TotalMilliseconds,
                Stopwatch.GetElapsedTime(serialized, flushed).TotalMilliseconds,
                Stopwatch.GetElapsedTime(flushed).TotalMilliseconds);
        }
        catch
        {
            File.Delete(output);
            throw;
        }
    }

    private static Circuit ReadDocument(string path, bool session, bool portable = false)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > MaxFileBytes) throw new InvalidDataException("File exceeds 1 MiB.");
        var project = JsonSerializer.Deserialize<Project>(stream, portable ? PortableJson : Json);
        if (project?.Version != Version) throw new InvalidDataException("Unsupported project version.");
        var c=project.Circuit;
        Validate(c, session);
        if(c.Speedway==SpeedwayRoute.None) c.Speedway=c.LegacySpeedway();
        // Old copies share their original's timing key, even after a rename.
        // Restore the missing Auto finish only for an exact template layout.
        if(c.Closed && c.VenuePaving==RoadFinish.Auto && c.Paving==RoadFinish.Auto && c.PatchSeed==0 &&
            (c.VenueId==null || c.VenueId.StartsWith("local-",StringComparison.Ordinal)))
            foreach(var template in PavedTemplates)
                if(c.Width==template.Width && c.Points.SequenceEqual(template.Points))
                {
                    c.VenuePaving=template.VenuePaving;
                    break;
                }
        return c;
    }

    private Circuit? Read(string path, bool session = false)
    {
        // A missing working copy or explicit name lookup may use the previous
        // version. Recovery never recreates files or changes the library.
        foreach (string candidate in new[] { path, path + ".bak" })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var c = ReadDocument(candidate, session);
                if (!session && FileName(c.Name) != Path.GetFileName(path))
                    throw new InvalidDataException("Project name does not match the file.");
                if (candidate != path) Log($"Recovered {c.Name} from backup", "warning");
                return c;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                Log($"Read failed for {Path.GetFileName(candidate)}: {ex.Message}", "error");
            }
        }
        return null;
    }

    private static void Validate(Circuit c, bool session)
    {
        if (c?.Name is null || (!ValidName(c.Name) && !(session && c.Name.Length == 0)))
            throw new InvalidDataException("Invalid circuit name.");
        if (c.VenueId != null || c.VenueName != null)
        {
            if (!ValidName(c.VenueName) || c.VenueId is null ||
                !(c.VenueId == Heathrow.Id ? c.VenueName == Heathrow.Venue :
                  c.VenueId == Indianapolis.Id ? c.VenueName == Indianapolis.Venue :
                  c.VenueId == Daytona.Id ? c.VenueName == Daytona.Venue :
                  c.VenueId == Kyalami.Id ? c.VenueName == Kyalami.Venue :
                  c.VenueId == Suzuka.Id ? c.VenueName == Suzuka.Venue :
                  c.VenueId == Fiorano.Id ? c.VenueName == Fiorano.Venue :
                  c.VenueId == Monza.Id ? c.VenueName == Monza.Venue :
                  c.VenueId == Lommel.Id ? c.VenueName == Lommel.Venue :
                  c.VenueId == BrandsHatch.Id ? c.VenueName == BrandsHatch.Venue :
                  c.VenueId == Donington.Id ? c.VenueName == Donington.Venue :
                  c.VenueId == Kestrel.Id ? c.VenueName == Kestrel.Venue :
                  c.VenueId == Snetterton.Id ? c.VenueName == Snetterton.Venue :
                  c.VenueId == Antwerp.Id ? c.VenueName == Antwerp.Venue :
                  c.VenueId.Length == 70 && c.VenueId.StartsWith("local-",StringComparison.Ordinal) &&
                  c.VenueId[6..] == FileName(c.VenueName!)[..64]))
                throw new InvalidDataException("Invalid venue identity.");
        }
        if (c.Points is null || c.Points.Count > 1024 || (c.Closed && c.Points.Count < 3))
            throw new InvalidDataException("A loop requires 3–1024 points. Open layouts allow 0–1024.");
        if(c.Speedway!=SpeedwayRoute.None && (!Enum.IsDefined(c.Speedway) ||
            c.VenueId!=(c.Speedway>=SpeedwayRoute.DaytonaOval ? Daytona.Id : Indianapolis.Id)))
            throw new InvalidDataException("Invalid speedway route for this venue.");
        if (!Enum.IsDefined(c.WoodlandStyle)) throw new InvalidDataException("Unknown woodland style.");
        if (c.Props is { } props && (props.Count>64 || props.Any(p=>!p.Valid())))
            throw new InvalidDataException("Invalid scenery. Use up to 64 objects, each 2–512 m wide and long.");
        if (Watercourse.Error(c.Rivers) is { } error) throw new InvalidDataException(error);
        if (c.Land is { Valid:false } || c.Sculpt is { } edits &&
            (edits.Count>LandRecipe.StrokeLimit || edits.Any(e=>!e.Valid)))
            throw new InvalidDataException("Invalid or unsupported terrain recipe or brush stroke.");
        if (c.Width is not (>= 1 and <= 100) || c.PitSide is not (-1 or 1)
            || c.PitSegment < -1 || c.PitSegment >= c.Points.Count)
            throw new InvalidDataException("Invalid road width or pit lane settings.");

        if (!Enum.IsDefined(c.Paving) || !Enum.IsDefined(c.VenuePaving)) throw new InvalidDataException("Unknown road finish.");
        if (!Enum.IsDefined(c.Pattern)) throw new InvalidDataException("Unknown kerb pattern.");
        if (!Enum.IsDefined(c.KerbMark)) throw new InvalidDataException("Unknown kerb emblem.");
        if (!Enum.IsDefined(c.Flag)) throw new InvalidDataException("Unknown circuit flag.");
        if (c.KerbStripe > 0xffffff || c.KerbBand > 0xffffff || c.KerbAccent > 0xffffff)
            throw new InvalidDataException("Kerb colours must be 24-bit RGB values.");
        double length = 0;
        for (int i = 0; i < c.Points.Count; ++i)
        {
            var knot = c.Points[i];
            if (!Enum.IsDefined(knot.Paving) || !Enum.IsDefined(knot.VenuePaving) || !Enum.IsDefined(knot.Strip))
                throw new InvalidDataException("Unknown road finish or strip.");
            if (!Enum.IsDefined(knot.Runoff) || knot.LeftBarrier is { } left && !Enum.IsDefined(left) ||
                knot.RightBarrier is { } right && !Enum.IsDefined(right))
                throw new InvalidDataException("Unknown barrier material.");
            if (knot.X is not (>= -100_000 and <= 100_000) || knot.Y is not (>= -100_000 and <= 100_000)
                || knot.Elevation is not (>= -10_000 and <= 10_000)
                || knot.Banking is not (>= -Geometry.MaxBanking and <= Geometry.MaxBanking)
                || knot.Width is not (null or (>= 1 and <= 100))
                || knot.Radius is not (>= 0 and <= 10_000) || !Enum.IsDefined(knot.Kerb))
                throw new InvalidDataException("Invalid corner coordinates, elevation, banking, radius or kerb.");
            if (i > 0 || c.Closed)
                length += Vector2.Distance(c.Points[i > 0 ? i - 1 : c.Points.Count - 1].Position, knot.Position);
        }
        if (length > 300_000) throw new InvalidDataException("Track exceeds 300 km.");
        if (!session && (c.StartDistance.HasValue || c.PitEntryDistance.HasValue ||
            c.PitExitDistance.HasValue || c.Points.Exists(p=>p.Width.HasValue || p.Banking!=0 || p.JumpBar || p.JumpRamp)) &&
            Geometry.ProfileError(c,Geometry.Build(c)) is { } problem)
            throw new InvalidDataException(problem);
    }

    // The standard enum converter combines comma-separated names as flags.
    // "indyOval, indyGrandPrix" would silently select a third route, IndyUsGp.
    private sealed class SpeedwayJson : JsonConverter<SpeedwayRoute>
    {
        public override SpeedwayRoute Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && reader.GetString() is string name &&
                Enum.TryParse<SpeedwayRoute>(name, true, out var route) && route != SpeedwayRoute.None &&
                name.Equals(Enum.GetName(route), StringComparison.OrdinalIgnoreCase)) return route;
            throw new JsonException("Expected a single speedway route name.");
        }

        public override void Write(Utf8JsonWriter writer, SpeedwayRoute value, JsonSerializerOptions options) =>
            writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        // A truncated object must not silently acquire the defaults for a new circuit.
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (type.Type != typeof(Project) && type.Type != typeof(Circuit) && type.Type != typeof(Knot) &&
                type.Type != typeof(LandRecipe) && type.Type != typeof(LandStroke) &&
                type.Type != typeof(TrackProp) && type.Type != typeof(RiverPoint)) return;
            foreach (var property in type.Properties)
            {
                // Older v1 tracks predate forest, kerb colours, elevation and banking.
                if (type.Type == typeof(Circuit) && property.Name is "forest" or "kerbStripe" or "kerbBand"
                    or "kerbAccent" or "pattern" or "kerbEmblem" or "kerbMark" or "flag" or "venueId" or "venueName" or "speedway"
                    or "dirtCourse" or "props" or "rivers" or "land" or "sculpt" or "venuePaving" or "paving" or "patchSeed" or "dressingSeed"
                    or "startDistance" or "pitEntryDistance" or "pitExitDistance" or "woodlandStyle") continue;
                if (type.Type == typeof(TrackProp) && property.Name is "width" or "length" or "treeVariant" or "shape") continue;
                if (type.Type == typeof(LandRecipe) && property.Name is "shape") continue;
                if (type.Type == typeof(Knot) && property.Name is "elevation" or "banking" or "leftBarrier"
                    or "rightBarrier" or "runoff" or "paving" or "venuePaving" or "strip" or "waterBridge" or "jumpBar" or "jumpRamp" or "width") continue;
                if (property.Get is not null) property.IsRequired = true;
            }
        });
        return new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            Converters = {
                new SpeedwayJson(),
                new JsonStringEnumConverter<LandPreset>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<LandTool>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<KerbMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<RunoffMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<RoadFinish>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<RoadStrip>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<BarrierMaterial>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<KerbPattern>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<KerbMark>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<PropKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<WaterShape>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
                new JsonStringEnumConverter<CircuitFlag>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
            }
        };
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException;

    /// <summary>Best effort. A read-only profile must still allow drawing and editing.</summary>
    public void Log(string message, string kind = "event")
    {
        runs?.Write(kind, message);
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "tracklab.log");
                if (File.Exists(path) && new FileInfo(path).Length >= MaxLogBytes)
                    File.Move(path, path + ".1", overwrite: true);
                string line = (message.Length > 2048 ? message[..2048] : message).ReplaceLineEndings(" ");
                File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {line}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (IsFileError(ex)) { }
    }
}
