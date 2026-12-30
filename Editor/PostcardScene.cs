using Godot;
using System;

namespace TrackLab;

// The cache stores a single shot from the venue's actual 3D renderer. Build
// the road on a worker, then hand the snapshot to its own viewport and world.
internal sealed record PostcardScene(Circuit Course,Layout Layout)
{
    // Older examples lack venue IDs. Preserve their original landmarks
    // through a rename without putting the user's title into the cache key.
    static readonly Circuit[] templates=[..Examples.All(),..Heathrow.Create(),..Antwerp.Create(),..Snetterton.Create(),
        Kyalami.Create(),Suzuka.Create(),Kestrel.GrandPrix(),Kestrel.Club(),..Monza.Create(),..Fiorano.Create(),..Lommel.Create(),
        ..Daytona.All(),..Indianapolis.All(),..BrandsHatch.Create(),..Donington.Create()];

    internal static PostcardScene? Build(Circuit course)
    {
        var layout=Geometry.Build(course);
        if(layout.Road.Length<2 || layout.Length<1) return null;
        course.Name="";
        course.VenueName=null;
        if(course.VenueId is not (Heathrow.Id or Antwerp.Id or Snetterton.Id or Kyalami.Id or Suzuka.Id or Kestrel.Id or Monza.Id or Fiorano.Id or Lommel.Id or BrandsHatch.Id or Donington.Id or Daytona.Id or Indianapolis.Id)) course.VenueId=null;
        foreach(var template in templates)
        {
            if(template.Points.Count!=course.Points.Count || !course.Closed || template.VenueId!=course.VenueId)
                continue;
            int i=0;
            while(i<course.Points.Count && course.Points[i].Position==template.Points[i].Position) i++;
            if(i==course.Points.Count) { course.Name=template.Name; break; }
        }
        return new(course,layout);
    }

    internal void Frame(CircuitWorld world,Camera3D camera)
    {
        camera.SetPerspective(38,.35f,4500);
        // Show the section that distinguishes each route. Build
        // restores these names only for a matching path. The oval at Indy
        // keeps the landmark view of the pagoda.
        (Vector3 eye,Vector3 target)? section=Course.Name switch {
            BrandsHatch.Indy => (new(78,79,-76),new(245,13,-12)),
            BrandsHatch.GrandPrix => (new(298,76,281),new(291,9,147)),
            Donington.National => (new(-126,87,-396),new(-327,25,-262)),
            Donington.GrandPrix => (new(-296,99,235),new(-151,26,118)),
            "Daytona Speedway" => (new(-119,32,356),new(14,3,436)),
            "Daytona Sports Car" => (new(-132,77,-244),new(-209,0,-365)),
            "Daytona NASCAR Road 2021" => (new(-487,61,321),new(-407,0,254)),
            "Indianapolis Grand Prix" => (new(49,56,-543),new(-51,0,-467)),
            "Indianapolis US GP 2002–07" => (new(223,98,397),new(94,0,309)),
            "Indianapolis Sports Car 2008–13" => (new(236,53,308),new(102,0,346)),
            "Indianapolis Runoffs 2017 / 2021" => (new(-342,87,-399),new(-220,0,-314)),
            _ => null
        };
        if(section is {} shot)
            camera.LookAtFromPosition(shot.eye,shot.target);
        else if(DecorationField.Bounds(Course) is {} area && (area.High-area.Low).Length()<1500)
        {
            // Frame a player's placed scenery, with enough pitch to see
            // streams passing under the road and space for the card label.
            var centre=(area.High+area.Low)*.5f;
            var target=new Vector3(centre.X,world.HeightAt(centre)+5,centre.Y);
            float reach=Math.Max(88,(area.High-area.Low).Length()*1.08f);
            world.AerialHaze(reach*1.35f);
            camera.LookAtFromPosition(target+new Vector3(-.25f,1.08f,.75f)*reach,target+Vector3.Right*(reach*.17f));
        }
        else if(Course.VenueId==Kestrel.Id && Course.Name.Length>0 && Layout.HasBridge)
        {
            // The two stock layouts share the crossing. Look along the
            // valley for the GP and down from the ridge for the Club.
            var centre=new Vector3(-16,17,42);
            var offset=Course.Name==Kestrel.Venue+" GP"?new Vector3(21,12,56):new Vector3(-42,36,-47);
            camera.LookAtFromPosition(centre+offset,centre);
        }
        else if(world.FlyoverSite is {} site)
        {
            // Aim slightly to one side to leave room for the original
            // circuit outline. Keep the principal landmark on an outer third.
            (float angle,float pitch,float radius,float side)=Course.Name switch {
                "Antwerp GP" => (-.76f,.19f,251,.33f),
                "Antwerp Historic" => (2.07f,.22f,224,-.32f),
                "Antwerp Docks" => (-.8f,.29f,144,.32f),
                "Heathrow GP" => (.98f,.15f,169,.36f),
                "Heathrow Club" => (1.86f,.25f,167,-.36f),
                "Heathrow Runway" => (1.48f,.05f,179,-.36f),
                "Monza GP" => (.74f,.26f,141,.30f),
                "Monza 1955" => (-1.6f,.37f,196,-.27f),
                "Monza Oval" => (2.35f,.48f,238,.18f),
                "Fiorano Veloce" => (.47f,.32f,122,.35f),
                "Fiorano Lenta" => (2.1f,.42f,152,-.33f),
                Lommel.Handling => (1.3f,.19f,160,.28f),
                Lommel.HighSpeed => (.84f,.47f,215,-.24f),
                Suzuka.Venue => (2.17f,.27f,124,.34f),
                Kyalami.Venue => (.26f,.34f,118,.09f),
                "Snetterton 300" => (-1.04f,.16f,79,.32f),
                "Snetterton 200" => (1.76f,.25f,98,-.32f),
                "Snetterton 100" => (-.67f,.21f,68,.33f),
                "Spa-Francorchamps" => (-.89f,.24f,59,.33f),
                "Circuit Zolder" => (-1.20f,.30f,64,.36f),
                "Highbank Oval" => (-.39f,.20f,156,-.33f),
                "Porto Mare" => (-.7f,.20f,107,.37f),
                "Meadow Club" => (-1.10f,.22f,93,.32f),
                "Silver Basin" => (.5f,.19f,102,-.32f),
                "Briarfall Park" => (-.7f,.23f,124,.35f),
                _ => (-.7f,.26f,Math.Clamp(2.1f*site.Height,58,224),.35f)
            };
            var orbit=new Vector3(Mathf.Sin(angle),pitch,Mathf.Cos(angle));
            var right=Vector3.Up.Cross(orbit).Normalized();
            // The cathedral's tall north belfry sits at the western end.
            var target=site.Name=="Onze-Lieve-Vrouwekathedraal"?site.Target+new Vector3(-51,-4,-16):site.Target;
            camera.LookAtFromPosition(target+orbit*radius,target+right*(radius*side));
        }
        else
        {
            // Saved layouts with no major prop use a low sweep down the
            // actual pit straight, with the player’s paint and grandstands.
            var start=Layout.Road[Math.Max(0,Array.FindIndex(Layout.Road,s=>s.Distance>=Layout.StartDistance))];
            var focus=new Vector3(start.Position.X,start.Height+4,start.Position.Y);
            var f=new Vector3(start.Tangent.X,0,start.Tangent.Y);
            var side=f.Cross(Vector3.Up)*Layout.PitSide;
            camera.LookAtFromPosition(focus-f*68-side*28+Vector3.Up*23,focus+side*13);
        }
    }
}
