namespace TrackLab;

/// <summary>One adult member of the service roster. The car supplies team colours.</summary>
public sealed record CrewLook(int Cut,int Height,int Chest,string Skin,string HairColour)
{
    public const int Count=14;
    // Gun technicians, removers, fitters and jack operators, in role order.
    static readonly CrewLook[] Roster=[
        new(0,176,1,"73422f","241b19"), new(1,168,0,"db9b74","5e3926"),
        new(2,184,1,"efc2a0","a86e38"), new(3,173,2,"502f26","231d1c"),
        new(1,163,1,"bd7952","281d1b"), new(2,189,2,"966043","553522"),
        new(3,178,0,"e7aa81","432a1f"), new(0,181,1,"ae6c48","1c1716"),
        new(2,185,0,"663828","231d1c"), new(3,170,1,"f0c4aa","8b4926"),
        new(0,179,1,"cc9064","352520"), new(1,166,2,"803f29","2e201b"),
        new(3,175,1,"b17752","312322"), new(0,183,0,"e2ad90","634e3e")
    ];
    public static CrewLook Default(int member)=>Roster[member];
}
