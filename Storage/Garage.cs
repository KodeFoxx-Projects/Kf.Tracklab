using System;
using System.IO;
using System.Text.Json;

namespace TrackLab;

/// <summary>One model and pattern selection per class, independent paint for each combination.</summary>
public sealed class Garage(string directory)
{
    public const int Patterns = 9;
    public const int Comet = Patterns;
    private const int GT = 1;
    public static int PatternCount(int car) => car == GT ? Patterns + 1 : Patterns;
    private const int Cars = 3, Models = 3, LegacyPatterns = 6, Channels = 3;
    private const int PaintSlots = Cars * Models * Patterns * Channels;

    // Each pattern has primary, secondary and detail colours shared by a class's three models.
    private static readonly string[,] Palettes =
    {
        // Formula
        { "ff3226", "111827", "ffd62e" },
        { "0e1e44", "f1f6fc", "00e7f2" },
        { "ff9820", "102449", "11efd1" },
        { "00674e", "f4fff7", "d4ff19" },
        { "f9f8f2", "1744ae", "f72743" },
        { "5427ac", "faf4df", "deff14" },
        { "142041", "e63046", "fff0cf" },
        { "e6f4ff", "1278bb", "ff5c00" },
        { "24123c", "ed3e89", "63fff1" },
        // GT
        { "00483f", "f9e8bc", "ff6532" },
        { "124bc8", "f5f8ff", "ffd21c" },
        { "292d38", "f3eb34", "ff382a" },
        { "97d9f9", "112647", "ff5f19" },
        { "801336", "ffead1", "ffb318" },
        { "ffd222", "171925", "217aff" },
        { "f8eaca", "144246", "dc462e" },
        { "101625", "dba045", "ffffed" },
        { "8d1635", "f75e32", "ffeb96" },
        // Truck
        { "ff7726", "142136", "d9ff1e" },
        { "0d3d9b", "ffd747", "fffaff" },
        { "242b31", "b5ff2c", "18e1fc" },
        { "f6f7fa", "bd132a", "092958" },
        { "e4cd9e", "193f49", "ff5913" },
        { "482c88", "7ffafa", "ff4087" },
        { "123852", "a8f4ec", "f59320" },
        { "86232f", "faf3e6", "191b23" },
        { "151927", "41afc6", "f8ed6d" },
    };

    // Keep the nine shared patterns at their original offsets. A v2 profile
    // without the GT-only design gets three unpainted triples automatically.
    private static readonly string[] CometPalette = ["e4ff24", "321466", "ff237e"];
    private sealed record Profile(int Version, int[] Variants, int[] Patterns, string?[] Paint)
    {
        public string?[] CometPaint { get; init; } = new string?[Models * Channels];
    }
    private readonly Profile _data = Load(directory);

    public int Variant(int car) => _data.Variants[car];
    public int Pattern(int car) => _data.Patterns[car];

    public void SelectVariant(int car, int model)
    {
        if ((uint)model >= Models) throw new ArgumentOutOfRangeException(nameof(model));
        _data.Variants[car] = model;
    }

    public void SelectPattern(int car, int pattern)
    {
        if ((uint)pattern >= PatternCount(car)) throw new ArgumentOutOfRangeException(nameof(pattern));
        _data.Patterns[car] = pattern;
    }

    private Span<string?> Colours(int car, int model, int pattern)
    {
        if ((uint)car >= Cars) throw new ArgumentOutOfRangeException(nameof(car));
        if ((uint)model >= Models) throw new ArgumentOutOfRangeException(nameof(model));
        if ((uint)pattern >= PatternCount(car)) throw new ArgumentOutOfRangeException(nameof(pattern));
        return pattern == Comet
            ? _data.CometPaint.AsSpan(model * Channels, Channels)
            : _data.Paint.AsSpan(((car * Models + model) * Patterns + pattern) * Channels, Channels);
    }

    public string Colour(int car, int channel) =>
        Colour(car, Variant(car), Pattern(car), channel);

    /// <summary>Read paint for a preview or film without changing the garage selection.</summary>
    public string Colour(int car, int model, int pattern, int channel) =>
        Colours(car, model, pattern)[channel] ??
        (pattern == Comet ? CometPalette[channel] : Palettes[car * Patterns + pattern, channel]);

    public void Paint(int car, int channel, string hex)
    {
        if (IsHex(hex)) Colours(car, Variant(car), Pattern(car))[channel] = hex.ToLowerInvariant();
    }

    public void Reset(int car) => Colours(car, Variant(car), Pattern(car)).Clear();

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "garage.json");
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(_data));
                File.Move(temp, path, overwrite: true);
                return true;
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (IsFileError(ex)) { return false; }
    }

    private static Profile Load(string directory)
    {
        var defaults = new Profile(2, new int[Cars], new int[Cars], new string?[PaintSlots]);
        try
        {
            string path = Path.Combine(directory, "garage.json");
            if (!File.Exists(path)) return defaults;
            using var file = File.OpenRead(path);
            if (file.Length > 16 * 1024) return defaults;
            var profile = JsonSerializer.Deserialize<Profile>(file);
            // v1 stored six adjacent paint triples per model. Expand each model separately
            // so that colours never move to another car when adding liveries.
            if (profile is { Version: 1, Variants.Length: Cars, Patterns.Length: Cars,
                             Paint.Length: Cars * Models * LegacyPatterns * Channels })
            {
                var expanded = new string?[PaintSlots];
                for (int i = 0; i < Cars * Models; i++)
                    Array.Copy(profile.Paint, i * LegacyPatterns * Channels, expanded, i * Patterns * Channels,
                        LegacyPatterns * Channels);
                for (int car = 0; car < Cars; car++)
                    if ((uint)profile.Patterns[car] >= LegacyPatterns) profile.Patterns[car] = 0;
                profile = profile with { Version = 2, Paint = expanded };
            }
            if (profile is not { Version: 2, Variants.Length: Cars, Patterns.Length: Cars, Paint.Length: PaintSlots })
                return defaults;
            if (profile.CometPaint is not { Length: Models * Channels })
                profile = profile with { CometPaint = new string?[Models * Channels] };
            for (int i = 0; i < Cars; i++)
            {
                if ((uint)profile.Variants[i] >= Models) profile.Variants[i] = 0;
                if ((uint)profile.Patterns[i] >= PatternCount(i)) profile.Patterns[i] = 0;
            }
            foreach (var paint in new[] { profile.Paint, profile.CometPaint })
            for (int i = 0; i < paint.Length; i++)
            {
                var colour = paint[i];
                paint[i] = IsHex(colour) ? colour!.ToLowerInvariant() : null;
            }
            return profile;
        }
        catch (Exception ex) when (IsFileError(ex)) { return defaults; }
    }

    private static bool IsHex(string? value) =>
        value is { Length: 6 } && !value.AsSpan().ContainsAnyExcept("0123456789abcdefABCDEF");

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException;
}
