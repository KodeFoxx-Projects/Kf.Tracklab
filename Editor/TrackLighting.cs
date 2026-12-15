using Godot;

namespace TrackLab;

public partial class Studio
{
    // Keep a single sun for the imported props, the landscape and the car.
    // The light remains active when an edit temporarily hides the props.
    void PrepareTrackLighting()
    {
        DirectionalLight3D? sun = null;
        foreach (var child in details.GetChildren())
            if (child is DirectionalLight3D light) { sun = light; break; }
        if (sun == null)
        {
            sun = new DirectionalLight3D();
            world.AddChild(sun);
        }
        else sun.Reparent(world, false);
        world.SetTrackSun(sun);
    }
}
