using System;
using System.Collections.Generic;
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
    private const int Version = 1;
    private const int MaxFileBytes = 1024 * 1024;
    private const int MaxLogBytes = 256 * 1024;
    private static readonly object LogLock = new();
    private static readonly JsonSerializerOptions Json = CreateOptions();
    private sealed record Project(int Version, Circuit Circuit);

    private string Circuits => Path.Combine(directory, "circuits");
    private string Session => Path.Combine(directory, "session.json");

    public Circuit? LoadSession() => Read(Session, session: true);

    public bool SaveSession(Circuit c)
    {
        try
        {
            Write(Session, c, session: true);
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            Log($"Autosave failed: {ex.Message}", "error");
            return false;
        }
    }

    public string[] ListNames()
    {
        if (!Directory.Exists(Circuits)) return Array.Empty<string>();
        var names = new List<string>();
        try
        {
            // Removing a named save outside the editor must keep it out of the
            // library even if a backup survives. Only list primary files.
            foreach (var path in Directory.EnumerateFiles(Circuits, "*.json"))
                if (Read(path) is { } c) names.Add(c.Name);
        }
        catch (Exception ex) when (IsFileError(ex)) { Log($"Library error: {ex.Message}", "error"); }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names.ToArray();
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
        if (stem.Length == 0) stem = "Untitled";
        for (int i = 1; ; i++)
        {
            string suffix = i == 1 ? " copy" : $" copy {i}";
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
            Log($"Copied {source.Name} to {copy.Name}", "design");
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
            Log($"Saved {c.Name}");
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

    private static void Write(string path, Circuit c, bool session = false, bool replace = true)
    {
        Validate(c, session);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // CreateNew makes an exclusive claim on a copy's final name. A check
        // followed by File.Move is not race-free on every target filesystem.
        string output = replace ? path + "." + Guid.NewGuid().ToString("N") + ".tmp" : path;
        var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                JsonSerializer.Serialize(stream, new Project(Version, c), Json);
                stream.Flush(flushToDisk: true);
            }
            if (!replace) return;
            if (File.Exists(path)) File.Replace(output, path, path + ".bak");
            else File.Move(output, path);
        }
        catch
        {
            File.Delete(output);
            throw;
        }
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
                using var stream = new FileStream(candidate, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length > MaxFileBytes) throw new InvalidDataException("File exceeds 1 MiB.");
                var project = JsonSerializer.Deserialize<Project>(stream, Json);
                if (project?.Version != Version) throw new InvalidDataException("Unsupported project version.");
                var c = project.Circuit;
                Validate(c, session);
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
        if (c.Points is null || c.Points.Count > 1024 || (c.Closed && c.Points.Count < 3))
            throw new InvalidDataException("A loop requires 3–1024 points. Open layouts allow 0–1024.");
        if (c.Width is not (>= 1 and <= 100) || c.PitSide is not (-1 or 1)
            || c.PitSegment < -1 || c.PitSegment >= c.Points.Count)
            throw new InvalidDataException("Invalid road width or pit lane settings.");

        double length = 0;
        for (int i = 0; i < c.Points.Count; ++i)
        {
            var knot = c.Points[i];
            if (knot.X is not (>= -100_000 and <= 100_000) || knot.Y is not (>= -100_000 and <= 100_000)
                || knot.Elevation is not (>= -10_000 and <= 10_000)
                || knot.Radius is not (>= 0 and <= 10_000) || !Enum.IsDefined(knot.Kerb))
                throw new InvalidDataException("Invalid corner coordinates, elevation, radius or kerb.");
            if (i > 0 || c.Closed)
                length += Vector2.Distance(c.Points[i > 0 ? i - 1 : c.Points.Count - 1].Position, knot.Position);
        }
        if (length > 300_000) throw new InvalidDataException("Track exceeds 300 km.");
    }

    private static JsonSerializerOptions CreateOptions()
    {
        // A truncated object must not silently acquire the defaults for a new circuit.
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (type.Type != typeof(Project) && type.Type != typeof(Circuit) && type.Type != typeof(Knot)) return;
            foreach (var property in type.Properties)
            {
                // Older v1 tracks predate the forest and elevation settings.
                if (type.Type == typeof(Circuit) && property.Name == "forest") continue;
                if (type.Type == typeof(Knot) && property.Name == "elevation") continue;
                if (property.Get is not null) property.IsRequired = true;
            }
        });
        return new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter<KerbMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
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
