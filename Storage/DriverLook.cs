namespace TrackLab;

/// <summary>One adult driver across all cars. Helmet artwork stays with each car.</summary>
public sealed record DriverLook
{
    public bool Female { get; init; }
    public int Build { get; init; }=1;
    public int Chest { get; init; }=1;
    public int Height { get; init; }=1;
    public int Suit { get; init; }
    public int Hair { get; init; }
    public int Face { get; init; }
    public string Skin { get; init; }="b97850";
    public string Eyes { get; init; }="553624";
    public string HairColour { get; init; }="2b201b";
    public string Primary { get; init; }="192552";
    public string Secondary { get; init; }="f6f7fb";
    public string Accent { get; init; }="ff5726";
}
