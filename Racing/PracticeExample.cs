using System;
using Pair = TrackLab.CornerPractice.Pair;

namespace TrackLab;

// Original test circuits. Run fresh private drivers for both classes without
// switching the player's circuit or inheriting a garage or timing record.
internal sealed class PracticeExample
{
    internal enum Bend { Hairpin, Crest, Linked }
    internal readonly Bend Kind;
    internal readonly Circuit Track;
    internal readonly Layout Course;
    internal readonly LineChoice Alternate;
    internal readonly Pair Formula,Clio;

    internal static Circuit CircuitFor(Bend bend)=>bend switch
    {
        Bend.Hairpin=>new()
        {
            Name="Hairpin",Closed=true,PitEnabled=false,Width=14,
            Points=[new(-500,0,65),new(0,0,18),new(-480,270,55),new(-650,270,60),new(-650,0,60)]
        },
        Bend.Crest=>new()
        {
            Name="Crest",Closed=true,PitEnabled=false,Width=16,
            Points=[new(-620,0,85),new(0,0,150,Elevation:24),new(90,65,112,Elevation:18),
                new(680,65,75,Elevation:-12),new(680,490,85),new(-620,490,70)]
        },
        Bend.Linked=>new()
        {
            Name="Opposite turns",Closed=true,PitEnabled=false,Width=14,
            Points=[new(-500,0,60),new(0,0,25),new(45,55,25),new(550,55,75),new(550,450,75),new(-500,450,60)]
        },
        _=>throw new ArgumentOutOfRangeException(nameof(bend))
    };

    internal PracticeExample(Bend bend)
    {
        Kind=bend;
        Track=CircuitFor(bend);
        Course=Geometry.Build(Track);
        var guide=new RaceLine(Track,Course);
        Alternate=bend switch {Bend.Hairpin=>LineChoice.VLine,Bend.Crest=>LineChoice.LateApex,_=>LineChoice.Compromise};
        Formula=Compare(CarClass.Formula);
        Clio=Compare(CarClass.ClioCup);
        Pair Compare(CarClass car)
        {
            var drill=new CornerPractice(Track,Course,guide,car,1);
            drill.Guide();
            var pair=drill.Lesson!;
            foreach(var line in new[]{LineChoice.Reference,Alternate})
            {
                drill.Retry(line,false);
                for(int tick=0;tick<120*60 && !drill.Finished;tick++) drill.Step(1f/120,0,0,0);
                if(!drill.Finished || !drill.Valid || pair.Rejected) { pair.Rejected=true; break; }
            }
            return pair;
        }
    }
}
