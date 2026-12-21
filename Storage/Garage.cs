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
    public const int SponsorSlots = 3;
    public static int SponsorCount => RaceDesigns.SponsorCount;
    private static int DesignSlots => Cars * Models * RaceDesigns.Count * Channels;
    private static int HelmetSlots => Cars * (RaceDesigns.Count+1) * Channels;
    private const int SponsorSlotsTotal = Cars * 2 * SponsorSlots;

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
    private static readonly string[,] HelmetPalettes =
    {
        { "ffc526", "172642", "f7f5e8" },
        { "eff7ff", "143f6c", "ff512b" },
        { "143142", "f2ba2b", "ed3829" }
    };

    // Keep the v2 fields at their original offsets. Earlier files simply
    // omit the new fields and open on their saved manual pattern.
    private sealed record Profile(int Version, int[] Variants, int[] Patterns, string?[] Paint)
    {
        public string?[] CometPaint { get; init; } = new string?[Models * Channels];
        public int[] Designs { get; init; } = [-1,-1,-1];
        public int[] Helmets { get; init; } = [-1,-1,-1];
        public int[] Numbers { get; init; } = [7,7,7];
        public int[] Sponsors { get; init; } = EmptySponsors();
        // The first saved catalogue had 54 entries and no explicit row width.
        public int DesignCount { get; init; } = 54;
        public string?[] DesignPaint { get; init; } = new string?[DesignSlots];
        public string?[] HelmetPaint { get; init; } = new string?[HelmetSlots];
    }

    private static int[] EmptySponsors()
    {
        var slots = new int[SponsorSlotsTotal];
        Array.Fill(slots,-1);
        return slots;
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
        _data.Designs[car] = -1;
    }

    public int Design(int car) => _data.Designs[car];
    public int HelmetDesign(int car) => _data.Helmets[car];
    public int Scheme(int car) => Design(car)<0 ? Pattern(car) : RaceDesigns.All[Design(car)].Scheme;
    public int HelmetScheme(int car) => HelmetDesign(car)<0 ? 0 : RaceDesigns.All[HelmetDesign(car)].Scheme;
    public int Number(int car) => _data.Numbers[car];

    private static int DesignIndex(int index) => index >= -1 && index < RaceDesigns.Count
        ? index : throw new ArgumentOutOfRangeException(nameof(index));

    public void SelectDesign(int car,int index) => _data.Designs[car]=DesignIndex(index);
    public void SelectHelmetDesign(int car,int index) => _data.Helmets[car]=DesignIndex(index);
    public void SetNumber(int car,int n) => _data.Numbers[car] = n is >=0 and <=99
        ? n : throw new ArgumentOutOfRangeException(nameof(n));

    private static int SponsorOffset(int car,int slot,bool helmet)
    {
        if ((uint)car>=Cars) throw new ArgumentOutOfRangeException(nameof(car));
        if ((uint)slot>=SponsorSlots) throw new ArgumentOutOfRangeException(nameof(slot));
        return (car*2+(helmet?1:0))*SponsorSlots+slot;
    }

    public int Sponsor(int car,int slot,bool helmet=false) => _data.Sponsors[SponsorOffset(car,slot,helmet)];
    public void SetSponsor(int car,int slot,int id,bool helmet=false) =>
        _data.Sponsors[SponsorOffset(car,slot,helmet)] = id >= -1 && id < SponsorCount
            ? id : throw new ArgumentOutOfRangeException(nameof(id));

    /// <summary>Explicitly select the main sponsor's design, preserving paint edits and all placements.</summary>
    public bool UseSponsorColours(int car,bool helmet=false)
    {
        int design=RaceDesigns.ForSponsor(Sponsor(car,0,helmet));
        if (design<0) return false;
        if (helmet) SelectHelmetDesign(car,design);
        else SelectDesign(car,design);
        return true;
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

    private Span<string?> BodyPaint(int car) => Design(car)<0 ? Colours(car,Variant(car),Pattern(car))
        : _data.DesignPaint.AsSpan(((car*Models+Variant(car))*RaceDesigns.Count+Design(car))*Channels, Channels);

    // Slot zero in each class holds the independent manual helmet palette.
    private Span<string?> HelmetPaint(int car) =>
        _data.HelmetPaint.AsSpan((car*(RaceDesigns.Count+1)+HelmetDesign(car)+1)*Channels, Channels);

    private static string PresetColour(int index,int channel)
    {
        var design=RaceDesigns.All[index];
        return channel switch {
            0=>design.Main,1=>design.Second,2=>design.Accent,
            _=>throw new ArgumentOutOfRangeException(nameof(channel))
        };
    }

    public string Colour(int car,int channel) => Design(car)<0
        ? Colour(car,Variant(car),Pattern(car),channel)
        : BodyPaint(car)[channel] ?? PresetColour(Design(car),channel);

    public string HelmetColour(int car,int channel) => HelmetPaint(car)[channel] ??
        (HelmetDesign(car)<0 ? HelmetPalettes[car,channel] : PresetColour(HelmetDesign(car),channel));

    /// <summary>Read paint for a preview or film without changing the garage selection.</summary>
    public string Colour(int car, int model, int pattern, int channel) =>
        Colours(car, model, pattern)[channel] ??
        (pattern == Comet ? CometPalette[channel] : Palettes[car * Patterns + pattern, channel]);

    public void Paint(int car, int channel, string hex)
    {
        if (IsHex(hex)) BodyPaint(car)[channel] = hex.ToLowerInvariant();
    }

    public void PaintHelmet(int car,int channel,string hex)
    {
        if (IsHex(hex)) HelmetPaint(car)[channel] = hex.ToLowerInvariant();
    }

    public void Reset(int car) => BodyPaint(car).Clear();
    public void ResetHelmet(int car) => HelmetPaint(car).Clear();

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

    // Each model (body) or class (helmet) owns a separate row. Copy rows
    // individually as new presets are appended so no paint crosses a boundary.
    private static string?[] ExpandPaint(string?[]? paint,int count,string?[] empty,int rows)
    {
        if (paint==null || count<1 || count>RaceDesigns.Count) return empty;
        int width=empty.Length/rows;
        int oldWidth=width-(RaceDesigns.Count-count)*Channels;
        if (paint.Length!=rows*oldWidth) return empty;
        if (width==oldWidth) return paint;
        for(int i=0;i<rows;i++)
            Array.Copy(paint,i*oldWidth,empty,i*width,oldWidth);
        return empty;
    }

    private static Profile Load(string directory)
    {
        var defaults = new Profile(2, new int[Cars], new int[Cars], new string?[PaintSlots])
            { DesignCount=RaceDesigns.Count };
        try
        {
            string path = Path.Combine(directory, "garage.json");
            if (!File.Exists(path)) return defaults;
            using var file = File.OpenRead(path);
            // Each fully painted entry is a quoted six-digit hex triplet and a comma.
            if (file.Length > 8192L + 9L*(PaintSlots+Models*Channels+DesignSlots+HelmetSlots)) return defaults;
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
            profile = profile with
            {
                Designs=profile.Designs is { Length: Cars } ? profile.Designs : defaults.Designs,
                Helmets=profile.Helmets is { Length: Cars } ? profile.Helmets : defaults.Helmets,
                Numbers=profile.Numbers is { Length: Cars } ? profile.Numbers : defaults.Numbers,
                Sponsors=profile.Sponsors is { Length: SponsorSlotsTotal } ? profile.Sponsors : defaults.Sponsors,
                DesignCount=RaceDesigns.Count,
                DesignPaint=ExpandPaint(profile.DesignPaint,profile.DesignCount,defaults.DesignPaint,Cars*Models),
                HelmetPaint=ExpandPaint(profile.HelmetPaint,profile.DesignCount,defaults.HelmetPaint,Cars)
            };
            for (int i = 0; i < Cars; i++)
            {
                if ((uint)profile.Variants[i] >= Models) profile.Variants[i] = 0;
                if ((uint)profile.Patterns[i] >= PatternCount(i)) profile.Patterns[i] = 0;
                if (profile.Designs[i]<-1 || profile.Designs[i]>=RaceDesigns.Count) profile.Designs[i]=-1;
                if (profile.Helmets[i]<-1 || profile.Helmets[i]>=RaceDesigns.Count) profile.Helmets[i]=-1;
                if ((uint)profile.Numbers[i]>99) profile.Numbers[i]=7;
            }
            for(int i=0;i<profile.Sponsors.Length;i++)
                if (profile.Sponsors[i]<-1 || profile.Sponsors[i]>=SponsorCount) profile.Sponsors[i]=-1;
            foreach (var paint in new[] { profile.Paint, profile.CometPaint, profile.DesignPaint, profile.HelmetPaint })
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
