using System;
using Godot;
using V = System.Numerics.Vector2;

namespace TrackLab;
public partial class Studio
{
    bool ghostEnabled;
    GhostLap? ghostBest;
    readonly GhostRecorder ghostRecorder = new();
    RaceCar? ghostCar;

    void ToggleGhost()
    {
        if (changingWeather) { Notify("Ghost paused in changing weather"); return; }
        if (race.IsPractice) return;
        ghostEnabled = !ghostEnabled;
        if (ghostEnabled)
        {
            LoadGhost();
            Notify(ghostBest == null ? "Ghost on · Set a clean manual best from the next lap" :
                "Ghost on · Manual best  " + TimeLabel(times.ByOwner![2][0]));
        }
        else
        {
            CloseGhost();
            Notify("Ghost off · Recording stopped");
        }
        SavePreferences();
        QueueRedraw();
    }

    void LoadGhost()
    {
        if (race.IsPractice || times.ByOwner == null) return;
        ghostBest = GhostLap.Decode(times.Ghost, layout.Length, times.ByOwner[2][0]);
    }

    void CloseGhost()
    {
        ghostBest = null;
        ghostRecorder.Reset();
        if (ghostCar != null)
        {
            ghostCar.Visible = false;
            ghostCar.QueueFree();
            ghostCar = null;
        }
    }

    void GhostStep()
    {
        if (ghostEnabled && !changingWeather) ghostRecorder.Step(race, layout.Length, StepTime);
    }

    // The ghost is a visual sibling. No simulation, skid marks, audio,
    // collision shapes, marshal signals or driver memory are attached to it.
    RaceCar CreateGhost()
    {
        var body = new RaceCar();
        AddChild(body);
        body.Setup(carClass, Variant);
        var tint = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(.2f, .84f, 1, .32f),
            EmissionEnabled = true, Emission = new Color(.02f, .28f, .39f),
            RimEnabled = true, Rim = .8f
        };
        void Paint(Node root)
        {
            if (root is GeometryInstance3D geometry)
            {
                // This ground quad depends on a soft shadow texture. Applying
                // the body tint to it would draw a cyan slab under the ghost.
                if (geometry.Name=="Contact") { geometry.Hide(); return; }
                geometry.MaterialOverride = tint;
                geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            foreach (var child in root.GetChildren()) Paint(child);
        }
        Paint(body);
        return body;
    }

    bool GhostVisible => ghostEnabled && ghostBest != null && !race.IsPractice && race.FlyingLap &&
        !race.PitRequested && !race.NeedsRecovery && !race.StagingCrash && !inRecovery &&
        race.LapTime <= times.ByOwner![2][0];

    void RenderGhost()
    {
        if (!GhostVisible)
        {
            if (ghostCar != null) ghostCar.Visible = false;
            return;
        }
        var pose = ghostBest!.AtTime(race.LapTime);
        ghostCar ??= CreateGhost();
        // Keep the live car readable at a near-perfect overlap.
        ghostCar.Visible = V.DistanceSquared(pose.Position, race.Position) > 1.5f;
        PlaceCar(ghostCar, pose.Position, pose.Heading, .03f);
    }

    Rect2 ghostBounds;
    void GhostHud()
    {
        if (!ghostEnabled || race.IsPractice || changingWeather || hudHidden || racePaused || inRecovery) return;
        float x = Size.X * .5f, y = Size.Y - 210;
        bool compare = ghostBest != null && race.FlyingLap && race.LapValid && !race.PitRequested;
        float delta = compare ? race.LapTime - ghostBest!.AtDistance(race.Progress) : 0;
        string status = compare ? Number(delta, "+0.000;-0.000;0.000") + " s" :
            ghostRecorder.Recording && !race.AutoDrive ? "REC" :
            ghostBest != null ? TimeLabel(times.ByOwner![2][0]) : "ARMED";
        ghostBounds=new(x-88,y-15,176,30);
        if(ghostBounds.Intersects(radioBounds))
        {
            // Use the gap beside the G meter first. Raising a centred
            // badge would cover the car in chase view.
            x=Size.X-328;
            ghostBounds=AboveOverlay(new(x-88,y-15,176,30),radioBounds);
            y=ghostBounds.GetCenter().Y;
        }
        Glass(x - 88, y - 15, 176, 30, .84f, .65f, 6);
        Label(usingPad?"GHOST":"G   GHOST", x - 76, y, 11, new Color("72e4ff"), bold);
        Label(status, x + 76, y, 13, !compare ? White : delta <= 0 ? GoColor : CoastColor, bold, 1);
    }
}
