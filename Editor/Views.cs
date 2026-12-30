using Godot;
using System;
using V = System.Numerics.Vector2;

namespace TrackLab;

public partial class Studio
{
    V centre, orbitCentre;
    float zoom = 1, fitScale = 1, yaw, pitch, orbitScale, orbitFit;
    float lapDistance, speed = 1;
    bool paused;
    Vector2 Project(V p) => MapCentre + Screen(p - centre) * zoom;
    V Ground(Vector2 p) => centre + Data(p - MapCentre) / zoom;
    static Vector3 World(V p, float h = 0) => new(p.X, h, p.Y);
    static (V low, V high) Bounds(Layout l)
    {
        if (l.Road.Length < 2) return (new(-475,-275),new(475,275));
        V low = l.Road[0].Position, high = low;
        foreach (Sample s in l.Road) { low = V.Min(low, s.Position); high = V.Max(high, s.Position); }
        return (low, high);
    }
    void Fit()
    {
        var (low, high) = Bounds(layout);
        if(track.Land!=null && track.Points.Count==0) { low=new(-600); high=new(600); }
        var scenery=DecorationField.Bounds(track);
        if(scenery is {} area)
        {
            low=V.Min(low,area.Low);
            high=V.Max(high,area.High);
        }
        V mid = (low + high) / 2;
        if (track.Points.Count == 1 && scenery==null) mid = track.Points[0].Position;
        if (Plan)
        {
            centre = mid;
            zoom = fitScale = Math.Clamp(Math.Min((MapWidth - 180) / (high.X - low.X + 30),
                (Canvas.Size.Y - (profile?303:152)) / (high.Y - low.Y + 40)), .05f, 4f);
        }
        else if (view == View.Orbit)
        {
            orbitCentre = mid;
            yaw = -.28f;
            pitch = .80f;
            orbitFit = orbitScale = Math.Clamp(Math.Min((MapWidth - 110) / (high.X-low.X + 205),
                (Canvas.Size.Y - 95) / ((high.Y-low.Y + .25f*(high.X-low.X) + 60)*MathF.Sin(pitch))), .05f, 6);
        }
        UpdateCamera();
        QueueRedraw();
    }
    void ZoomAt(float factor, Vector2 focus)
    {
        if (Plan)
        {
            V anchor = Ground(focus);
            zoom = Math.Clamp(zoom * factor, .045f, 16);
            centre += anchor - Ground(focus);
        }
        else if (view == View.Orbit)
        {
            V anchor = OrbitDelta(focus - Size / 2);
            orbitScale = Math.Clamp(orbitScale * factor, .045f, 20);
            orbitCentre += anchor - OrbitDelta(focus - Size / 2);
        }
        UpdateCamera();
        QueueRedraw();
    }
    V OrbitDelta(Vector2 d) => Data(new Vector2(d.X, d.Y / MathF.Sin(pitch)).Rotated(-yaw)) / orbitScale;
    void SetView(View next)
    {
        if (next == view) return;
        View previous = view;
        if (next == View.Lap)
        {
            if (!track.Closed || layout.Length < 10)
            {
                LogDesign("Editor view rejected · Lap · reason=circuit not closed");
                Notify("Close the circuit for a lap preview");
                return;
            }
            PrepareDrivingRoad();
            beforeLap = view;
            lapDistance = 0;
            paused = false;
        }
        bool resetOrbit = next == View.Orbit && view != View.Lap;
        view = next;
        if(previous==View.Lap) RestoreDesignRoad();
        if (resetOrbit) Fit();
        else UpdateCamera();
        LogDesign($"Editor view · {previous}->{next}");
        QueueRedraw();
    }
    void UpdateCamera()
    {
        if (Size.Y <= 0 || home) return;
        if (view==View.Race) { if(!inRecovery) FollowCar(0); return; }
        if (view == View.Lap)
        {
            float d = layout.StartDistance + lapDistance;
            V a = OnLap(d - 16), b = OnLap(d + 22);
            camera.SetPerspective(61, .65f, 4500);
            camera.LookAtFromPosition(World(a, 10.5f+Geometry.HeightAt(layout,d-16)), World(b, 1+Geometry.HeightAt(layout,d+22)));
            return;
        }
        bool largeOrbit=!Plan && orbitScale<.22f;
        camera.SetOrthogonal(Size.Y / (Plan ? zoom : orbitScale), 2, largeOrbit?24000:8000);
        if (Plan)
        {
            centre = V.Clamp(centre, new(-6000), new(6000));
            camera.Position = World(Ground(Size/2), 2800);
            camera.Rotation = new Vector3(-Mathf.Pi/2, 0, 0);
        }
        else
        {
            orbitCentre = V.Clamp(orbitCentre, new(-6000), new(6000));
            var delta = new Vector3(0, MathF.Sin(pitch), MathF.Cos(pitch)).Rotated(Vector3.Up, yaw);
            var centre3D=World(orbitCentre,(lowHeight+highHeight)*.5f);
            camera.LookAtFromPosition(centre3D + delta*(largeOrbit?11500:3650), centre3D);
        }
    }
    V OnLap(float distance) => OnTrack(layout,distance);
    static V OnTrack(Layout layout,float distance)
    {
        var road = layout.Road;
        if (layout.Length <= 0) return default;
        float d = Mathf.PosMod(distance, layout.Length);
        int lo = 0, hi = road.Length - 1;
        while (lo + 1 < hi)
        {
            int m = (lo + hi) / 2;
            if (road[m].Distance <= d) lo = m; else hi = m;
        }
        return V.Lerp(road[lo].Position, road[hi].Position,
            (d-road[lo].Distance) / Math.Max(.0001f,road[hi].Distance-road[lo].Distance));
    }
}
