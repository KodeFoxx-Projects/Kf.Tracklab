using System;
using System.Linq;
using System.Text;
using Godot;

namespace TrackLab;

/// <summary>One atlas for the garage, numbers, livery and helmet. IDs are stored in player profiles.</summary>
public static class SponsorMarks
{
    // IDs 0–53 are the original list. New IDs append in save order.
    private readonly record struct Mark(string Name,string Paper,string Ink,string Accent,int Symbol);
    private static readonly Mark[] Catalogue = [
        new("Apple",    "11141b","ffffff","f3f5fa",0),
        new("Microsoft","ffffff","25303c","1483dc",1),
        new("Mac",      "e3ecf3","172435","1973cf",2),
        new("KodeFoxx", "172234","ffffff","ff7536",3),
        new("TrackLab", "161825","fff9ea","ff2939",4),
        new("Voltix",   "caff27","15222d","172b36",5),
        new("Sirocco",  "ac1731","fffdeb","ffb935",6),
        new("Auralis",  "08334e","eaf5fe","6ceaef",7),
        new("Cresto",   "edebda","10305a","c22827",8),
        new("Orbitec",  "203ca7","ffffff","ffb226",9),
        new("Redline",  "ff3431","190f21","ffffff",10),
        new("Solara",   "fff5ed","68262f","fa6c26",11),
        new("Beacon",   "182728","fbffd5","98ef43",12),
        new("Alpinaut", "0e6098","f1f8fe","bcecff",8),
        new("Crossjet", "c12224","ffffff","ffffff",13),
        new("Quay",     "01b4cf","0a2941","ffffff",14),
        new("Helix",    "60168e","ffffff","f7bf44",15),
        new("Octane",   "ffae20","221738","e63d14",16),
        new("Velo",     "fff7da","222032","d12625",17),
        new("Forge",    "24202b","fffefa","da4128",18),
        new("Mach",     "ea4244","151327","fbeedb",19),
        new("Vantage",  "0b4d43","fcf5dd","edcc7a",20),
        new("Kite",     "f4f4f2","365290","007d81",21),
        new("Cobalt",   "151f66","e7eefa","4bafff",22),
        new("Basalt",   "131b23","f8ecdf","f5b859",23),
        new("Echo",     "c8f3fc","172940","1189ab",12),
        new("Tempo",    "791b35","f5ecdf","ffad5c",10),
        new("Halcyon",  "fed182","272039","6d4bb6",11),
        new("Strada",   "13523e","ffffff","6fce78",17),
        new("Pylon",    "ff6830","18202e","ffecba",18),
        new("Argon",    "d7eee7","163753","036499",16),
        new("Brass",    "2d1f24","edc359","fffbdd",20),
        new("Prism",    "5032a8","fff9ec","ff6897",21),
        new("Nord",     "c2d7ee","1d3552","ffffff",8),
        new("Torque",   "d9ff84","19162a","078863",9),
        new("Vortex",   "090f1d","f6ffe9","00ced2",15),
        new("Enduro",   "a51631","f7f0dc","edba64",19),
        new("Arrow",    "ffeee2","111d44","d52c3b",6),
        new("Hydro",    "194cce","f0fdff","26ecea",14),
        new("Pulse",    "f0ffa0","341d5a","ca1e52",7),
        new("Mistral",  "184256","fff6f3","b2eaef",13),
        new("Copper",   "2e1821","ffbc90","ff8c56",22),
        new("Belva",    "ffe748","133238","17615c",23),
        new("Frost",    "295283","eaf2ff","62d9f9",21),
        new("Quanta",   "3b1644","ffffff","ff2588",9),
        new("Rivet",    "eeeff6","2b2838","dc3920",16),
        new("Sable",    "282417","ffe3ae","ad9d81",20),
        new("Reverb",   "ff6193","25192a","fffaf6",12),
        new("Tempest",  "121227","eaf9fa","f1ec28",5),
        new("Aurora",   "032e33","e4f9ef","52fbbc",7),
        new("Rapide",   "fff6eb","20368f","ed212c",10),
        new("Meridian", "18262e","fefded","ffd883",11),
        new("Spindle",  "eac5fa","2f1142","7a2caf",15),
        new("Vector",   "1c242c","eaffdb","f05330",17)
    ];
    private readonly record struct Brand(string Name,string Hex,bool LightTile=false);
    private static readonly Brand[] Brands = [
        new("Spotify", "1ED760"),
        new("Mercedes", "C0C0C0"),
        new("Ferrari", "D40000",true),
        new("McLaren", "FF0000",true),
        new("Aston Martin", "00665E"),
        new("Porsche", "B12B28",true),
        new("BMW", "0066B1",true),
        new("Audi", "BB0A30"),
        new("Ford", "00274E",true),
        new("Lamborghini", "B6A272"),
        new("Toyota", "EB0A1E"),
        new("Honda", "E40521",true),
        new("Hyundai", "002C5E"),
        new("Volkswagen", "151F5D"),
        new("Renault", "FFCC33",true),
        new("Nissan", "C3002F"),
        new("Chevrolet", "CD9834"),
        new("Tesla", "CC0000"),
        new("Mazda", "101010"),
        new("Bentley", "333333",true),
        new("Red Bull", "DB0A40",true),
        new("Shell", "FFD500",true),
        new("Subaru", "013C74"),
        new("Volvo", "003057"),
        new("Suzuki", "E30613",true),
        new("Citroën", "DA291C"),
        new("Peugeot", "000000"),
        new("Kia", "05141F"),
        new("Fiat", "941711"),
        new("SEAT", "33302E",true),
        new("DHL", "FFCC00",true),
        new("FedEx", "4D148C",true),
        new("UPS", "150400"),
        new("Mini", "000000",true),
        new("Airbus", "00205B"),
        new("Boeing", "1D439C",true),
        new("Lufthansa", "05164D"),
        new("Emirates", "D71921"),
        new("KLM", "00A1DE",true),
        new("Ryanair", "073590"),
        new("Adidas", "000000"),
        new("Nike", "111111",true),
        new("Puma", "242B2F"),
        new("Under Armour", "1D1D1D",true),
        new("New Balance", "CF0A2C"),
        new("Reebok", "E41D1B",true),
        new("Nikon", "FFE100",true),
        new("Fujifilm", "FB0020",true),
        new("Garmin", "000000"),
        new("Kodak", "ED0000",true),
        new("Coca-Cola", "D00013"),
        new("Burger King", "D62300",true),
        new("McDonald's", "FBC817"),
        new("Starbucks", "006241"),
        new("IKEA", "0058A3"),
        new("Bose", "000000",true),
        new("Opel", "F7FF14",true),
        new("ASUS", "000000"),
        new("ŠKODA", "0E3A2F"),
        new("3M", "FF0000",true),
        new("Samsung", "1428A0"),
        new("Sony", "FFFFFF"),
        new("LG", "A50034",true),
        new("Panasonic", "0049AB"),
        new("Intel", "0071C5",true),
        new("NVIDIA", "76B900"),
        new("AMD", "ED1C24"),
        new("Dell", "007DB8",true),
        new("HP", "0096D6"),
        new("Lenovo", "E2231A",true),
        new("Google", "4285F4",true),
        new("YouTube", "FF0000",true),
        new("Netflix", "E50914"),
        new("eBay", "E53238",true),
        new("TikTok", "000000"),
        new("WhatsApp", "25D366",true),
        new("Instagram", "FF0069"),
        new("Facebook", "0866FF"),
        new("Zoom", "0B5CFF",true),
        new("Shopify", "7AB55C"),
        new("Visa", "1A1F71"),
        new("MasterCard", "EB001B",true),
        new("PayPal", "002991",true),
        new("Revolut", "191C1F"),
        new("American Express", "2E77BC"),
        new("Wise", "9FE870",true),
        new("Airbnb", "FF5A5F",true),
        new("Booking.com", "003A9A"),
        new("Uber", "000000"),
        new("Lyft", "FF00BF",true),
        new("Vodafone", "E60000"),
        new("Orange", "FF7900",true),
        new("Verizon", "CD040B",true),
        new("Telefónica", "0066FF"),
        new("Bosch", "EA0016",true),
        new("Motorola", "E1140A"),
        new("Siemens", "009999",true),
        new("Cisco", "1BA0D7"),
        new("Nokia", "005AFF"),
        new("Xiaomi", "FF6900")
    ];
    public static readonly string[] Names = Catalogue.Select(mark=>mark.Name)
        .Concat(Brands.Select(mark=>mark.Name)).ToArray();

    public static string Placement(CarClass model,int variant,int slot,bool helmet)
    {
        (string a,string b,string c)=helmet ? ("Brow","Back","Temples") : (model,variant) switch
        {
            (CarClass.Formula,0)=>("Sidepods","Rear wing","Front wing"),
            (CarClass.Formula,1)=>("Sides","Rear wing","Nose"),
            (CarClass.Formula,2)=>("Sidepods","Pod tops","Rear wing"),
            (CarClass.GT,0)=>("Doors","Bonnet","Rear wing"),
            (CarClass.GT,1)=>("Doors","Sills","Tail"),
            (CarClass.GT,2)=>("Rear wing","Sills","Endplates"),
            (CarClass.ClioCup,_)=>("Doors","Bonnet","Tail"),
            (CarClass.M2CS,_)=>("Doors","Rear wing","Bonnet"),
            (CarClass.FunCup,_)=>("Doors","Rear wing","Bonnet"),
            (CarClass.Truck,1)=>("Doors","Bumper","Arches"),
            (CarClass.MonsterTruck or CarClass.StadiumTruck,_)=>("Doors","Tailgate","Grille"),
            _=>("Sides","Rear wing","Bumper")
        };
        return slot switch { 0=>a,1=>b,2=>c,_=>"" };
    }

    // The gallery button supplies contrast. Its surface is never baked
    // into the logo artwork or projected onto a car or helmet.
    public static bool LightTile(int id) => id<Catalogue.Length ?
        new Color(Catalogue[id].Paper).Luminance>.55f : Brands[id-Catalogue.Length].LightTile;

    public static Rect2 Region(int id) => id>=0 && id<Names.Length
        ? new Rect2(id%8*192+3,id/8*64+1,186,62) : default;

    public static Texture2D Texture(Node owner)
    {
        const string key="_tracklab_mark_atlas";
        var tree=owner.IsInsideTree()?owner.GetTree():null;
        if(tree!=null && tree.HasMeta(key))
        {
            using var cached=tree.GetMeta(key);
            if(cached.AsGodotObject() is Texture2D existing) return existing;
        }
        using var image=ReadAtlas()??DrawAtlas();
        var atlas=ImageTexture.CreateFromImage(image);
        tree?.SetMeta(key,atlas);
        return atlas;
    }

    const string AtlasPath="res://Assets/Sponsors/Atlas.res";

    static Image? ReadAtlas()
    {
        if(!ResourceLoader.Exists(AtlasPath) || ResourceLoader.Load(AtlasPath) is not Image image)
            return null;
        if(image.GetSize()==new Vector2I(1536,1344) && image.GetFormat()==Image.Format.Rgba8 && image.HasMipmaps())
            return image;
        image.Dispose();
        return null;
    }

    // Rebuild only on explicit request in the editor workshop check.
    internal static void VerifyAtlas(bool bake)
    {
        using var source=DrawAtlas(requireLogos:true);
        if(bake && ResourceSaver.Save(source,AtlasPath,ResourceSaver.SaverFlags.Compress)!=Error.Ok)
            throw new InvalidOperationException("Could not save the livery atlas.");
        using var packed=ReadAtlas();
        if(packed==null || !source.GetData().AsSpan().SequenceEqual(packed.GetData()))
            throw new InvalidOperationException("Refresh the sponsor atlas with --workshop-probe --bake-sponsors.");
    }

    static Image DrawAtlas(bool requireLogos=false)
    {
        const string sheet="res://Assets/Sponsors/Marks.svg";
        using var logos=ResourceLoader.Exists(sheet)?ResourceLoader.Load<Texture2D>(sheet)?.GetImage():null;
        bool branded=logos!=null && logos.GetSize()==new Vector2I(1536,832) &&
            (!logos.IsCompressed() || logos.Decompress()==Error.Ok);
        if(requireLogos && !branded) throw new InvalidOperationException("Missing sponsor source artwork.");
        var svg=new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='1536' height='1344'>");
        for(int i=0;i<Names.Length+10;i++)
        {
            if(branded && (i<3 || i>=Catalogue.Length && i<Names.Length)) continue;
            svg.Append($"<g transform='translate({i%8*192} {i/8*64})'>");
            if(i<Catalogue.Length) Emblem(svg,Catalogue[i]);
            else if(i<Names.Length)
            {
                var brand=Brands[i-Catalogue.Length];
                string text=new(brand.Name.Normalize(NormalizationForm.FormD).ToUpperInvariant()
                    .Where(char.IsAsciiLetterOrDigit).ToArray());
                var colour=new Color(brand.Hex).SrgbToLinear();
                string paper=.2126f*colour.R+.7152f*colour.G+.0722f*colour.B>.18f?"141921":"fff8ec";
                Emblem(svg,new(text,paper,brand.Hex,brand.Hex,10));
            }
            else
            {
                svg.Append("<rect width='192' height='64' fill='#fff8ec'/>");
                // A near-square sample area keeps the mip level consistent
                // in X and Y, preserving the counters on small race numbers.
                svg.Append($"<path transform='translate(81 10) scale(3.75 3.65)' fill='none' stroke='#141921' stroke-width='2.5' stroke-linejoin='round' stroke-linecap='square' d='{Digits[i-Names.Length]}'/>");
            }
            svg.Append("</g>");
        }
        var image=new Image();
        if(image.LoadSvgFromString(svg.Append("</svg>").ToString())!=Error.Ok)
        {
            image.Dispose();
            throw new InvalidOperationException("The livery atlas could not be rasterized.");
        }
        if(branded)
        {
            logos!.Convert(image.GetFormat());
            // Three legacy real-world brands, then the consecutive new IDs.
            for(int i=0;i<3+Brands.Length;i++)
            {
                int id=i<3?i:Catalogue.Length+i-3;
                image.BlitRect(logos,new Rect2I(i%8*192,i/8*64,192,64),new Vector2I(id%8*192,id/8*64));
            }
        }
        // Dilate RGB only, so minification never picks up a black fringe.
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return image;
    }

    private static void Emblem(StringBuilder svg,Mark mark)
    {
        svg.Append($"<g transform='translate(10 10)' fill='#{mark.Accent}'>{Symbols[mark.Symbol]}</g>");
        var word=mark.Name.ToUpperInvariant();
        float width=116f/(word.Length*12-4);
        float height=Math.Clamp(1.7f*width,1.8f,2.95f);
        // Tight upright technology marks, oblique motorsport marks and open,
        // round lettering for the travel and energy marques.
        bool round=mark.Symbol is 0 or 1 or 2 or 7 or 9 or 11 or 12 or 14 or 15;
        string angle=round?"0":"-11";
        svg.Append(FormattableString.Invariant(
            $"<g transform='translate({(round?63:67)} {32-height*6}) skewX({angle}) scale({width} {height})' fill='none' stroke='#{mark.Ink}' stroke-width='{(round?2:2.55f)}' stroke-linejoin='round' stroke-linecap='{(round?"round":"square")}'>"));
        for(int i=0;i<word.Length;i++)
            svg.Append($"<path transform='translate({12*i} 0)' d='{(char.IsAsciiDigit(word[i])?Digits[word[i]-'0']:Letters[word[i]-'A'])}'/>");
        svg.Append("</g>");
    }

    // Hand-lettered single-stroke uppercase and race numerals in an 8 × 12 grid.
    private static readonly string[] Letters = [
        "M0 12L4 0 8 12M2 8H6","M0 0H5Q8 0 8 3T5 6H0M5 6Q8 6 8 9T5 12H0V0",
        "M8 1Q0 -3 0 6T8 11","M0 0H3Q8 0 8 6T3 12H0Z","M8 0H0V12H8M0 6H6",
        "M8 0H0V12M0 6H6","M8 1Q0 -3 0 6T8 11V7H5","M0 0V12M8 0V12M0 6H8",
        "M1 0H7M4 0V12M1 12H7","M2 0H8V8Q8 12 4 12T0 8","M0 0V12M8 0L0 7M4 4L8 12",
        "M0 0V12H8","M0 12V0L4 7 8 0V12","M0 12V0L8 12V0",
        "M4 0Q8 0 8 4V8Q8 12 4 12T0 8V4Q0 0 4 0Z","M0 12V0H5Q8 0 8 3T5 6H0",
        "M4 0Q8 0 8 4V8Q8 12 4 12T0 8V4Q0 0 4 0ZM5 9L8 12",
        "M0 12V0H5Q8 0 8 3T5 6H0M4 6L8 12","M8 1C-1 -3 -3 5 4 6S9 15 0 11",
        "M0 0H8M4 0V12","M0 0V8Q0 12 4 12T8 8V0","M0 0L4 12 8 0",
        "M0 0L1 12 4 6 7 12 8 0","M0 0L8 12M0 12L8 0","M0 0L4 6 8 0M4 6V12","M0 0H8L0 12H8"
    ];
    private static readonly string[] Digits = [
        "M2 0H6L8 2V10L6 12H2L0 10V2Z","M1 3L5 0V12","M0 2L2 0H6L8 2V5L0 10V12H8",
        "M0 0H6L8 2V4L6 6 8 8V10L6 12H0M3 6H6","M5 0L0 7V8H8M7 4V12",
        "M8 0H0V6H6L8 8V10L6 12H0","M7 0H2L0 2V10L2 12H6L8 10V8L6 6H0",
        "M0 0H8V2L3 12","M2 6L0 4V2L2 0H6L8 2V4L6 6H2L0 8V10L2 12H6L8 10V8L6 6",
        "M1 12H6L8 10V2L6 0H2L0 2V4L2 6H8"
    ];
    private static readonly string[] Symbols = [
        "<path d='M22 13Q36 5 41 16L26 26 40 30Q31 49 23 41Q11 47 5 31Q-2 5 22 13M21 10Q19 1 32 0Q32 9 21 10'/>",
        "<path d='M1 1H21V21H1Z' fill='#f25022'/><path d='M23 1H43V21H23Z' fill='#7fba00'/><path d='M1 23H21V43H1Z' fill='#00a4ef'/><path d='M23 23H43V43H23Z' fill='#ffb900'/>",
        "<path d='M3 35V9Q3 4 8 4H36Q41 4 41 9V35ZM8 30H36V9H8ZM0 38H44L40 42H4Z' fill-rule='evenodd'/>",
        "<path d='M1 1L15 9H29L43 1L37 29L22 44L7 29ZM8 14L18 29L8 24ZM36 14L26 29L36 24Z' fill-rule='evenodd'/>",
        "<path d='M1 4H43L37 13H26L9 40H0L17 13H0ZM31 16H40L30 31H42L36 40H16Z'/>",
        "<path d='M21 0H38L25 17H41L6 44L16 25H2Z'/>",
        "<path d='M0 4L23 22 0 40H15L38 22 15 4ZM0 14L12 22 0 30Z'/>",
        "<path d='M0 22H8L15 3L22 30L29 10L35 22H44V28H32L30 23L21 43L14 18L11 28H0Z'/>",
        "<path d='M0 39L18 3L27 19L32 10L44 39ZM11 31L18 17L25 31Z' fill-rule='evenodd'/>",
        "<path d='M6 22A16 16 0 1 0 38 22A16 16 0 1 0 6 22M0 39L44 4L39 17L11 39Z' fill-rule='evenodd'/>",
        "<path d='M0 39L13 5H20L7 39ZM12 39L25 5H32L19 39ZM24 39L37 5H44L31 39Z'/>",
        "<path d='M2 22A20 20 0 0 1 42 22ZM3 25H41L39 30H5ZM7 33H37L31 38H13Z'/>",
        "<path d='M1 18H7V26H1ZM10 10H16V34H10ZM19 2H25V42H19ZM28 8H34V36H28ZM37 16H43V28H37Z'/>",
        "<path d='M0 23L17 16L19 3H25L27 16L44 23V29L26 25L25 35L31 40H13L19 35L18 25L0 29Z'/>",
        "<path d='M1 15Q12 4 22 13T43 11V20Q32 31 22 22T1 24ZM1 29Q12 18 22 27T43 25V34Q32 45 22 36T1 38Z'/>",
        "<path d='M5 3H39L27 22L39 41H5L17 22ZM16 9L22 17L28 9ZM16 35H28L22 27Z' fill-rule='evenodd'/>",
        "<path d='M11 3H33L44 22L33 41H11L0 22ZM17 14H27L32 22L27 30H17L12 22Z' fill-rule='evenodd'/>",
        "<path d='M0 4H13L22 25L31 4H44L22 43Z'/>",
        "<path d='M22 0L44 22L22 44L0 22ZM22 13L31 22L22 31L13 22Z' fill-rule='evenodd'/>",
        "<path d='M0 8H44L33 18H19L29 36H15L7 18ZM24 21H40L34 27H28Z'/>",
        "<path d='M3 9L14 22L22 4L30 22L41 9L36 33H8ZM8 36H36V41H8Z'/>",
        "<path d='M22 1L42 18L22 43L2 18ZM22 8V32L34 18Z' fill-rule='evenodd'/>",
        "<path d='M1 10L15 3L22 16L29 3L43 10L30 24L43 36L29 41L22 30L15 41L1 36L14 24Z'/>",
        "<path d='M0 42V6L10 2V42ZM15 42V10L25 6V42ZM30 42V14L40 10V42Z'/>"
    ];
}
