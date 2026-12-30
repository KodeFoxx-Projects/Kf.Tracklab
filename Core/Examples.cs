namespace TrackLab;

public static class Examples
{
    // New instances on every call so edits never change a template.
    public static Circuit[] All() => new[]
    {
        new Circuit
        {
            Name = "Briarfall Park",
            Closed = true,
            Width = 17f,
            // The western descent after the concrete bowl looks over this shelf.
            Sculpt = [new(LandTool.Raise,-664,58,200,10,0), new(LandTool.Raise,-664,58,200,9,0)],
            Props = [new(PropKind.Lake,-664,58,0) { Width=168, Length=312 }],
            Points = new()
            {
                new(-394, 273, 52, Elevation: 7),
                new(345, 273, 80, Elevation: 7),
                new(483, 123, 51, Elevation: 5),
                // Climb through the right-left, crest between T4 and T5.
                new(257, 18, 60, Elevation: 20, Banking: 6),
                new(455, -241, 53, Elevation: 41, Banking: -10),
                new(183, -285, 100, Elevation: 43, Banking: -3),
                new(92, -220, 70, Elevation: 35, Banking: -4),
                new(145, -32, 90, Elevation: 18),
                new(62, 74, 62, Elevation: 12),
                new(-99, 39, 43, Elevation: 10),
                // Straight markers bound the slabs on the low side of
                // the bowl, leaving a continuous asphalt line above.
                new(-60.65f, -162.5f, 45, Elevation: 26)
                    { Paving=RoadFinish.Concrete, Strip=RoadStrip.Left },
                new(-40, -271, 57, Elevation: 30, Banking: -15)
                    { Paving=RoadFinish.Concrete, Strip=RoadStrip.Left },
                new(-145.3f, -254.8f, 45, Elevation: 31),
                new(-274, -235, 88, Elevation: 33, Banking: -3),
                new(-480, -58, 95, Elevation: 18, Banking: -5),
                new(-450, 52, 48, Elevation: 11),
                new(-232, 107, 40, Elevation: 8)
            }
        },
        new Circuit
        {
            Name = "Porto Mare",
            VenuePaving = RoadFinish.Worn,
            Closed = true,
            Width = 16f,
            PitSide = -1,
            Points = new()
            {
                new(-452, 185, 60),
                new(223, 295, 94),
                new(487, 53, 105),
                new(481, -164, 47),
                new(343, -160, 51),
                new(271, 64, 51),
                new(140, 119, 41),
                new(73, 34, 24),
                new(124, -146, 41),
                new(-92, -293, 81),
                new(-432, -276, 39),
                new(-176, -141, 28),
                new(-203, -48, 30),
                new(-372, -28, 41)
            }
        },
        new Circuit
        {
            Name = "Silver Basin",
            Closed = true,
            Width = 18f,
            Points = new()
            {
                new(-408, 222, 169),
                new(365, 222, 186),
                new(461, -107, 146),
                new(16, -259, 185),
                new(-473, -112, 142)
            }
        },
        // The Eifel variation has enlarged clearances
        // and editable arcs in place of multi-apex or banked turns.
        new Circuit
        {
            Name = "Eifel GP",
            VenuePaving = RoadFinish.Worn,
            Closed = true,
            Forest = true,
            Width = 17f,
            Points = new()
            {
                // Final turn onto the pit straight
                new(884, -240, 49, Elevation: 52),
                // Opening hairpin and arena
                new(-77, -89, 23, Elevation: 52),
                new(151, -232, 64, Elevation: 47),
                new(-200, -350, 36, Elevation: 45),
                new(-15, -179, 51, Elevation: 43),
                // South loop and double-apex hairpin
                new(-391, 144, 73, Elevation: 32),
                new(-251, 337, 48, Elevation: 28),
                new(-530, 339, 140, Elevation: 12),
                new(-844, 493, 56, Elevation: 0),
                new(-884, 370, 53, Elevation: 0),
                // Fast esses
                new(-492, 299, 71, Elevation: 17),
                new(-514, 157, 104, Elevation: 25),
                new(-170, -85, 98, Elevation: 34),
                new(-342, -352, 81, Elevation: 41),
                // Back straight into the final chicane
                new(123, -493, 231, Elevation: 46),
                new(569, -321, 33, Elevation: 54),
                new(554, -438, 33, Elevation: 55),
                new(819, -388, 141, Elevation: 53)
            }
        },
        new Circuit
        {
            Name = "Spa-Francorchamps",
            VenuePaving = RoadFinish.Fresh,
            KerbBand = Circuit.DefaultAccent,
            Closed = true,
            Forest = true,
            Width = 15f,
            PitSegment = 0,
            Points = new()
            {
                // SPW LiDAR, relative to 367 m DNG. See docs/Belgian-elevations.md. The pit
                // straight is levelled. Compound turns use separate editable arcs.
                // Pit exit to La Source
                new(-510, -239, 22, Elevation: 46),
                new(-1143, -46, 24, Elevation: 46),
                new(-899, -298, 236, Elevation: 40.5f),
                // Eau Rouge, Raidillon and Kemmel
                new(-554, -460, 131, Elevation: 22.5f),
                new(-461, -549, 100, Elevation: 32.5f),
                new(-342, -536, 134, Elevation: 45.5f),
                new(-48, -628, 212, Elevation: 60),
                // Les Combes and Malmedy
                new(799, -667, 54, Elevation: 97),
                new(830, -562, 54, Elevation: 101.5f),
                new(968, -584, 84, Elevation: 101.5f),
                // Bruxelles, No Name and Pouhon
                new(1143, -101, 36, Elevation: 84.5f),
                new(854, -373, 92, Elevation: 64),
                new(365, -379, 143, Elevation: 28.5f),
                new(341, -164, 117, Elevation: 15),
                // Fagnes, Stavelot and Paul Frère
                new(741, 138, 71, Elevation: 10),
                new(607, 274, 65, Elevation: 10.5f),
                new(814, 522, 76, Elevation: 4),
                new(601, 668, 136, Elevation: 0),
                new(369, 427, 272, Elevation: 11),
                // Blanchimont and Bus Stop
                new(244, -23, 226, Elevation: 18),
                new(37, -161, 189, Elevation: 26),
                new(-230, -110, 246, Elevation: 32),
                new(-521, -139, 23, Elevation: 42)
            }
        },
        new Circuit
        {
            Name = "Circuit Zolder",
            VenuePaving = RoadFinish.Patched,
            Closed = true,
            Forest = true,
            Width = 14f,
            PitSegment = 0,
            Points = new()
            {
                // DHMV II DTM relative to 31 m TAW. Two collinear handles model crests.
                // Main straight, Eerste Linkse and Sterrenwacht
                new(144, 86, 26, Elevation: 6),
                new(-507, 121, 65, Elevation: 6),
                new(-510, 484, 84, Elevation: 0),
                // Kanaalbocht and Lucien Bianchi
                new(-734, 383, 108, Elevation: 0),
                new(-713, 26, 88, Elevation: 1),
                // Kleine Chicane and the crest before Sacramentsheuvel
                new(-103, -24, 35, Elevation: 5.75f),
                new(-69, -99, 34, Elevation: 6),
                new(70, -177, 150, Elevation: 10.5f),
                new(209, -255, 170, Elevation: 2.75f),
                // Villeneuve and Terlamen
                new(270, -407, 28, Elevation: 1.5f),
                new(348, -417, 21, Elevation: 1.75f),
                new(361, -470, 24, Elevation: 1.25f),
                new(516, -484, 90, Elevation: 1.25f),
                // Crest and descent to Bolderberg
                new(626, -248.5f, 130, Elevation: 5),
                new(736, -13, 36, Elevation: 3),
                // Jochen Rindt and the Jacky Ickx chicane
                new(625, -22, 82, Elevation: 3.25f),
                new(557, -1, 82, Elevation: 3.5f),
                new(153, 4, 24, Elevation: 5.5f)
            }
        },
        new Circuit
        {
            Name="Highbank Oval", Closed=true, Width=15, PitSegment=0, PitSide=-1,
            VenuePaving = RoadFinish.Fresh,
            Points=new()
            {
                new(-532,196,195,Banking:-14), new(532,196,195,Banking:-14),
                new(532,-196,195,Banking:-14), new(-532,-196,195,Banking:-14)
            }
        },
        new Circuit
        {
            Name="Meadow Club", Closed=true, Width=15, PitSegment=0, PitSide=-1,
            VenuePaving = RoadFinish.Patched,
            Points=new()
            {
                new(-249,126,56), new(249,126,48), new(249,-95,64),
                new(78,-133,65), new(-58,-42,54), new(-249,-92,71)
            }
        }
    };
}
