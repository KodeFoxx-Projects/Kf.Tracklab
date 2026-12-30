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
    private const int LegacyCars = 3, Models = 3, LegacyPatterns = 6, Channels = 3;
    private const int MonsterTruck = 5, MonsterModels = 10;
    public const int Cars = 8;
    private const int LegacyRows = LegacyCars * Models, CupRows = LegacyRows + 2;
    private const int TruckRows = CupRows + MonsterModels + 1;
    private const int ModelRows = TruckRows + 1;
    private const int PaintSlots = ModelRows * Patterns * Channels;
    private static int CarId(int car) => (uint)car<Cars ? car : throw new ArgumentOutOfRangeException(nameof(car));
    public static int PatternCount(int car) => CarId(car) == GT ? Patterns + 1 : Patterns;
    public static int ModelCount(int car) => CarId(car) switch
    {
        <LegacyCars => Models, MonsterTruck => MonsterModels, _ => 1
    };
    // Keep saved rows stable. The single-model classes follow the ten monsters.
    private static int ModelRow(int car,int model)
    {
        if ((uint)model>=ModelCount(car)) throw new ArgumentOutOfRangeException(nameof(model));
        return car switch
        {
            <LegacyCars => car*Models+model,
            <MonsterTruck => LegacyRows+car-LegacyCars,
            MonsterTruck => CupRows+model,
            _ => CupRows+MonsterModels+(car-MonsterTruck-1)
        };
    }
    public const int SponsorSlots = 3;
    public static int SponsorCount => RaceDesigns.SponsorCount;
    private static int DesignSlots => ModelRows * RaceDesigns.Count * Channels;
    private static int HelmetSlots => Cars * (RaceDesigns.Count+1) * Channels;
    private const int SponsorSlotsTotal = Cars * 2 * SponsorSlots;

    // Each pattern has primary, secondary and detail colours.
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
        // Renault Clio Cup
        { "ffcf12", "222830", "fffdf5" },
        { "0577cc", "fcfdff", "fbda1c" },
        { "e4f0e2", "183825", "f45225" },
        { "a71832", "fff1db", "19222f" },
        { "f7f4eb", "233f87", "e62b30" },
        { "ff6b25", "2d264d", "f5f2ea" },
        { "193147", "00cebd", "fbea3a" },
        { "086645", "d3ff33", "dae7e8" },
        { "37125e", "ff5479", "faeb8e" },
        // BMW M2 CS Racing
        { "f8fbff", "0963b7", "ea2239" },
        { "14336f", "39aafa", "eeedfa" },
        { "19605d", "161b22", "ecc58f" },
        { "bb1b24", "28232c", "ffffed" },
        { "c8d1d9", "212d39", "ffa91d" },
        { "ffd439", "181911", "db3145" },
        { "163442", "f6f7ed", "76eac8" },
        { "3d2659", "d8cdff", "77bdee" },
        { "181818", "f44814", "c6cfd1" },
        // Monster trucks
        { "1353bb", "f5f8ff", "ef3926" },
        { "ffc524", "2c1742", "ff4c74" },
        { "1d272e", "b6fc42", "f7fbef" },
        { "ea4c0d", "ffeabc", "23525c" },
        { "4b2476", "d2fcff", "ff6731" },
        { "c1ff00", "161b28", "fc4b30" },
        { "f8efdb", "502f21", "e24125" },
        { "007663", "ffc85c", "152739" },
        { "c22950", "22242f", "85dff8" },
        // Stadium trucks
        { "ff5321", "111835", "f8ffc2" },
        { "11b9ed", "fbfcff", "183168" },
        { "7829a9", "fcd427", "1f172e" },
        { "ce1536", "181c27", "f4e3bf" },
        { "f0f3ff", "098788", "f45c14" },
        { "ffc112", "2f394d", "146df9" },
        { "354130", "e1ca9b", "ff570c" },
        { "ff3270", "2c1f46", "4ed6df" },
        { "092b5a", "ef4132", "f7faff" },
        // Fun Cup
        { "00bca9", "122739", "fff19c" },
        { "ee3427", "f9eddb", "22304c" },
        { "546fff", "ffffff", "ff8435" },
        { "ffae27", "5a205b", "fff9ec" },
        { "ebe6d9", "226240", "ef4c34" },
        { "16213e", "fa5295", "f9e153" },
        { "c83274", "d7fbf1", "3c1b35" },
        { "3b4763", "f2f4fb", "f64e3c" },
        { "8acc2e", "1c3744", "fff3da" },
    };

    // The first livery identifies each show truck, even before a custom repaint.
    private static readonly string[,] MonsterStripes =
    {
        { "1353bb", "f5f8ff", "ef3926" }, // Ridgeback
        { "171227", "7334ac", "80fcce" }, // Nightjar
        { "0188a2", "08294c", "acfff9" }, // Breakwater
        { "cb2824", "fff0bd", "f8ba18" }, // Firewatch
        { "ad5526", "211c21", "fbd684" }, // Copperhead
        { "eafaff", "174584", "2de9f8" }, // Icebreaker
        { "c58f4b", "302923", "ffcb52" }, // Sandcat
        { "373d5d", "e2ecff", "eafa2d" }, // Thunderhead
        { "225945", "ffe178", "fb611d" }, // Sawtooth
        { "ed286a", "2f1e75", "fffdb2" }  // Wild Comet
    };

    // Keep the nine shared patterns at their original offsets. A v2 profile
    // without the GT-only design gets three unpainted triples automatically.
    private static readonly string[] CometPalette = ["e4ff24", "321466", "ff237e"];
    private static readonly string[,] HelmetPalettes =
    {
        { "ffc526", "172642", "f7f5e8" },
        { "eff7ff", "143f6c", "ff512b" },
        { "143142", "f2ba2b", "ed3829" },
        { "222830", "ffcf12", "fffdf5" },
        { "0963b7", "f8fbff", "ea2239" },
        { "154fa3", "fafff2", "f85723" },
        { "111835", "ff5321", "f8ffc2" },
        { "122739", "00bca9", "fff19c" }
    };

    // Version 4 appended the trucks. Version 5 appends Fun Cup.
    private sealed record Profile(int Version, int[] Variants, int[] Patterns, string?[] Paint)
    {
        public string?[] CometPaint { get; init; } = new string?[Models * Channels];
        public int[] Designs { get; init; } = Filled(Cars,-1);
        public int[] Helmets { get; init; } = Filled(Cars,-1);
        public int[] Numbers { get; init; } = Filled(Cars,7);
        public int[] Sponsors { get; init; } = Filled(SponsorSlotsTotal,-1);
        // The first saved catalogue had 54 entries and no explicit row width.
        public int DesignCount { get; init; } = 54;
        public string?[] DesignPaint { get; init; } = new string?[DesignSlots];
        public string?[] HelmetPaint { get; init; } = new string?[HelmetSlots];
        public DriverLook? Driver { get; set; }
        public CrewLook[]? Crew { get; set; }
        public DriverLook?[]? Drivers { get; set; }
        public CrewLook?[]? Engineers { get; set; }
    }

    private static int[] Filled(int count,int value)
    {
        var slots = new int[count];
        Array.Fill(slots,value);
        return slots;
    }

    private readonly Profile _data = Load(directory);

    // Radio bank order is stable. The four shared voices start with matching
    // features, but each role keeps its own edits.
    static readonly DriverLook[] DriverDefaults=[
        new() { Face=2,Hair=0,Skin="b97850",HairColour="2b201b" }, // John
        new() { Build=2,Height=2,Chest=0,Hair=1,Skin="482a20",HairColour="18171a",Eyes="38231e" }, // Bryce
        new() { Female=true,Build=0,Height=0,Hair=2,Face=1,Skin="eac099",HairColour="984c2e",Eyes="78884f" }, // Cori
        new() { Female=true,Hair=1,Chest=2,Face=2,Skin="8d5033",HairColour="6d442f",Eyes="916135" } // Kristin
    ];
    static CrewLook SharedEngineer(int index,int cut)
    {
        var d=DriverDefaults[index];
        return new(cut,164+12*d.Height,d.Chest,d.Skin,d.HairColour);
    }
    static readonly CrewLook[] EngineerDefaults=[
        SharedEngineer(0,0),SharedEngineer(1,2),SharedEngineer(2,1),SharedEngineer(3,3),
        new(0,182,0,"ce9269","8f8e93"),new(3,169,1,"d9a77f","d9b979")
    ];
    internal static DriverLook DefaultDriver(int index)=>DriverDefaults[index];
    internal static CrewLook DefaultEngineer(int index)=>EngineerDefaults[index];
    int driverVoice=-1,engineerVoice=-1;

    public void SelectVoices(int driver,int engineer)
    {
        if((uint)driver>=DriverDefaults.Length) throw new ArgumentOutOfRangeException(nameof(driver));
        if((uint)engineer>=EngineerDefaults.Length) throw new ArgumentOutOfRangeException(nameof(engineer));
        // The preferences file identifies the owner of the previous single
        // portrait. Bind it once in memory, leaving the next save explicit.
        if(_data.Drivers==null)
        {
            _data.Drivers=new DriverLook?[DriverDefaults.Length];
            _data.Drivers[driver]=_data.Driver;
        }
        if(_data.Engineers==null)
        {
            _data.Engineers=new CrewLook?[EngineerDefaults.Length];
            if(_data.Crew is {Length:CrewLook.Count} roster)
                _data.Engineers[engineer]=roster[CrewLook.Engineer];
        }
        driverVoice=driver;
        engineerVoice=engineer;
    }

    public DriverLook? Driver=>driverVoice<0?_data.Driver:_data.Drivers![driverVoice];
    public CrewLook Crew(int member)=>member==CrewLook.Engineer && engineerVoice>=0
        ? _data.Engineers![engineerVoice]??DefaultEngineer(engineerVoice)
        : _data.Crew is {} roster && member<roster.Length?roster[member]:CrewLook.Default(member);

    static CrewLook CleanMember(CrewLook item,CrewLook fallback)=>item with {
        Cut=(uint)item.Cut<4?item.Cut:fallback.Cut,
        Height=item.Height is >=163 and <=189?item.Height:fallback.Height,
        Chest=(uint)item.Chest<3?item.Chest:fallback.Chest,
        Skin=IsHex(item.Skin)?item.Skin.ToLowerInvariant():fallback.Skin,
        HairColour=IsHex(item.HairColour)?item.HairColour.ToLowerInvariant():fallback.HairColour
    };

    static CrewLook[]? CleanCrew(CrewLook[]? input,CrewLook? engineer=null)
    {
        if(input is not {Length:CrewLook.Count or CrewLook.PitCount}) return null;
        // Keep 14-entry rosters distinguishable until voices are selected.
        var result=new CrewLook[input.Length];
        for(int i=0;i<result.Length;i++)
        {
            var fallback=i==CrewLook.Engineer && engineer!=null?engineer:CrewLook.Default(i);
            result[i]=input[i] is {} item?CleanMember(item,fallback):fallback;
        }
        return result;
    }

    public bool SaveCrew(CrewLook[] choices)
    {
        var fallback=engineerVoice<0?null:DefaultEngineer(engineerVoice);
        if(choices is not {Length:CrewLook.Count} || CleanCrew(choices,fallback) is not {} roster) return false;
        var old=_data.Crew;
        var prior=engineerVoice<0?null:_data.Engineers![engineerVoice];
        if(engineerVoice>=0) _data.Engineers![engineerVoice]=roster[CrewLook.Engineer];
        _data.Crew=roster;
        if(Save()) return true;
        _data.Crew=old;
        if(engineerVoice>=0) _data.Engineers![engineerVoice]=prior;
        return false;
    }

    // Saving appearance is explicit. Never leave a failed draft in memory
    // where it could be accidentally persisted by the next helmet repaint.
    public bool SaveDriver(DriverLook choice)
    {
        var old=_data.Driver;
        var prior=Driver;
        _data.Driver=CleanDriver(choice,driverVoice<0?null:DefaultDriver(driverVoice));
        if(driverVoice>=0) _data.Drivers![driverVoice]=_data.Driver;
        if(Save()) return true;
        _data.Driver=old;
        if(driverVoice>=0) _data.Drivers![driverVoice]=prior;
        return false;
    }

    static DriverLook CleanDriver(DriverLook d,DriverLook? defaults=null)
    {
        defaults??=new DriverLook();
        static string Colour(string? s,string fallback)=>IsHex(s)?s!.ToLowerInvariant():fallback;
        return d with
        {
            Build=(uint)d.Build<3?d.Build:defaults.Build,
            Chest=(uint)d.Chest<3?d.Chest:defaults.Chest,
            Height=(uint)d.Height<3?d.Height:defaults.Height,
            Suit=(uint)d.Suit<3?d.Suit:defaults.Suit,
            Hair=(uint)d.Hair<5?d.Hair:defaults.Hair,
            Face=(uint)d.Face<3?d.Face:defaults.Face,
            Skin=Colour(d.Skin,defaults.Skin), Eyes=Colour(d.Eyes,defaults.Eyes),
            HairColour=Colour(d.HairColour,defaults.HairColour),
            Primary=Colour(d.Primary,defaults.Primary), Secondary=Colour(d.Secondary,defaults.Secondary),
            Accent=Colour(d.Accent,defaults.Accent)
        };
    }

    public int Variant(int car) => _data.Variants[CarId(car)];
    public int Pattern(int car) => _data.Patterns[CarId(car)];

    public void SelectVariant(int car, int model)
    {
        if ((uint)model >= ModelCount(car)) throw new ArgumentOutOfRangeException(nameof(model));
        _data.Variants[car] = model;
    }

    public void SelectPattern(int car, int pattern)
    {
        if ((uint)pattern >= PatternCount(car)) throw new ArgumentOutOfRangeException(nameof(pattern));
        _data.Patterns[car] = pattern;
        _data.Designs[car] = -1;
    }

    public int Design(int car) => _data.Designs[CarId(car)];
    public int HelmetDesign(int car) => _data.Helmets[CarId(car)];
    public int Scheme(int car) => Design(car)<0 ? Pattern(car) : RaceDesigns.All[Design(car)].Scheme;
    public int HelmetScheme(int car) => HelmetDesign(car)<0 ? 0 : RaceDesigns.All[HelmetDesign(car)].Scheme;
    public int Number(int car) => _data.Numbers[CarId(car)];

    private static int DesignIndex(int index) => index >= -1 && index < RaceDesigns.Count
        ? index : throw new ArgumentOutOfRangeException(nameof(index));

    public void SelectDesign(int car,int index) => _data.Designs[CarId(car)]=DesignIndex(index);
    public void SelectHelmetDesign(int car,int index) => _data.Helmets[CarId(car)]=DesignIndex(index);
    public void SetNumber(int car,int n) => _data.Numbers[CarId(car)] = n is >=0 and <=99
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
        int row=ModelRow(car,model);
        if ((uint)pattern >= PatternCount(car)) throw new ArgumentOutOfRangeException(nameof(pattern));
        return pattern == Comet
            ? _data.CometPaint.AsSpan(model * Channels, Channels)
            : _data.Paint.AsSpan((row * Patterns + pattern) * Channels, Channels);
    }

    private Span<string?> BodyPaint(int car) => Design(car)<0 ? Colours(car,Variant(car),Pattern(car))
        : _data.DesignPaint.AsSpan((ModelRow(car,Variant(car))*RaceDesigns.Count+Design(car))*Channels, Channels);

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
        (pattern == Comet ? CometPalette[channel] :
            car == MonsterTruck && pattern == 0 ? MonsterStripes[model,channel] :
            Palettes[car * Patterns + pattern, channel]);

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

    // v1 had six standard patterns, v2 added more patterns and presets, and
    // v3 adds classes. Copy each old row into the wider matrix independently.
    private static T[] Expand<T>(T[]? prior,int rows,int width,T[] defaults,int newWidth)
    {
        if(prior==null || prior.Length!=rows*width) return defaults;
        if(prior.Length==defaults.Length && width==newWidth) return prior;
        for(int i=0;i<rows;i++)
            Array.Copy(prior,i*width,defaults,i*newWidth,width);
        return defaults;
    }

    private static Profile Load(string directory)
    {
        var defaults = new Profile(5, new int[Cars], new int[Cars], new string?[PaintSlots])
            { DesignCount=RaceDesigns.Count };
        try
        {
            string path = Path.Combine(directory, "garage.json");
            if (!File.Exists(path)) return defaults;
            using var file = File.OpenRead(path);
            // Each fully painted entry is a quoted six-digit hex triplet and a comma.
            if (file.Length > 8192L + 9L*(PaintSlots+Models*Channels+DesignSlots+HelmetSlots)) return defaults;
            var saved = JsonSerializer.Deserialize<Profile>(file);
            if (saved is not { Version: >=1 and <=5 }) return defaults;
            int classes=saved.Version switch { <3=>LegacyCars, 3=>5, 4=>7, _=>Cars };
            int rows=saved.Version switch { <3=>LegacyRows, 3=>CupRows, 4=>TruckRows, _=>ModelRows };
            int patterns=saved.Version==1 ? LegacyPatterns : Patterns;
            if (saved.Variants?.Length!=classes || saved.Patterns?.Length!=classes ||
                saved.Paint?.Length!=rows*patterns*Channels) return defaults;
            // Do not trust a file-supplied count in any allocation or row offset.
            int designs=saved.DesignCount>0 && saved.DesignCount<=RaceDesigns.Count ? saved.DesignCount : 0;
            if(saved.Drivers?.Length==DriverDefaults.Length)
            {
                defaults.Drivers=saved.Drivers;
                for(int i=0;i<saved.Drivers.Length;i++)
                    if(saved.Drivers[i] is {} d) defaults.Drivers[i]=CleanDriver(d,DefaultDriver(i));
            }
            if(saved.Engineers?.Length==EngineerDefaults.Length)
            {
                defaults.Engineers=saved.Engineers;
                for(int i=0;i<saved.Engineers.Length;i++)
                    if(saved.Engineers[i] is {} e) defaults.Engineers[i]=CleanMember(e,DefaultEngineer(i));
            }
            var profile=defaults with
            {
                Driver=saved.Driver is {} look?CleanDriver(look):null,
                Crew=CleanCrew(saved.Crew),
                Variants=Expand(saved.Variants,classes,1,defaults.Variants,1),
                Patterns=Expand(saved.Patterns,classes,1,defaults.Patterns,1),
                Paint=Expand(saved.Paint,rows,patterns*Channels,defaults.Paint,Patterns*Channels),
                CometPaint=saved.CometPaint is { Length: Models*Channels } ? saved.CometPaint : defaults.CometPaint,
                Designs=Expand(saved.Designs,classes,1,defaults.Designs,1),
                Helmets=Expand(saved.Helmets,classes,1,defaults.Helmets,1),
                Numbers=Expand(saved.Numbers,classes,1,defaults.Numbers,1),
                Sponsors=Expand(saved.Sponsors,classes,2*SponsorSlots,defaults.Sponsors,2*SponsorSlots),
                DesignPaint=Expand(saved.DesignPaint,rows,designs*Channels,defaults.DesignPaint,RaceDesigns.Count*Channels),
                HelmetPaint=Expand(saved.HelmetPaint,classes,(designs+1)*Channels,defaults.HelmetPaint,
                    (RaceDesigns.Count+1)*Channels)
            };
            for (int i = 0; i < Cars; i++)
            {
                if ((uint)profile.Variants[i] >= ModelCount(i)) profile.Variants[i] = 0;
                if ((uint)profile.Patterns[i] >= (saved.Version==1 ? LegacyPatterns : PatternCount(i))) profile.Patterns[i] = 0;
                if (profile.Designs[i]<-1 || profile.Designs[i]>=designs) profile.Designs[i]=-1;
                if (profile.Helmets[i]<-1 || profile.Helmets[i]>=designs) profile.Helmets[i]=-1;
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
