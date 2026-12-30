using System;
using System.Numerics;

namespace TrackLab;

/// <summary>GT reference line. Position and target speed (m/s) share the road sample indices.
/// Sector boundaries are road distances in metres from the start stripe.</summary>
public sealed class RaceLine
{
    const float MaxSpeed = 80f, Lateral = 14f, Drive = 6f, Brake = 12f;
    public Vector2[] Positions { get; }
    public float[] Speeds { get; }
    public float[] Sectors { get; } = new float[2];

    public RaceLine(Circuit c, Layout layout)
    {
        var road = layout.Road;
        Positions = new Vector2[road.Length];
        Speeds = new float[road.Length];
        for (int i = 0; i < road.Length; ++i) Positions[i] = road[i].Position;
        if (!c.Closed || road.Length < 8 || layout.Length < 10 || road[0].Position != road[^1].Position)
            return;

        // Uniform spacing keeps the curvature calculation independent of tessellation.
        int n = 3 * Math.Clamp((int)MathF.Ceiling(layout.Length / 27f), 4, 1365);
        float ds = layout.Length / n;
        var centers = new Vector2[n];
        var normals = new Vector2[n];
        var bend = new float[n];
        var margin = new float[n];
        float Available(float width) => MathF.Max(0, .5f * (width > 0 ? width : c.Width) - 1.45f);
        int j = 0;
        for (int i = 0; i < n; ++i)
        {
            float s = i * ds;
            while (j + 2 < road.Length && road[j + 1].Distance < s) ++j;
            var a = road[j];
            var b = road[j+1];
            float t = (s - a.Distance) / Math.Max(.001f, b.Distance - a.Distance);
            centers[i] = Vector2.Lerp(a.Position, b.Position, t);
            normals[i] = Right(Vector2.Lerp(a.Tangent, b.Tangent, t));
            margin[i] = Available(a.Width + (b.Width-a.Width)*t);
        }
        var offsets = new float[n];
        // A coarse full-lap pass moves the line through long sweepers before
        // resolving short chicanes on the fine grid.
        if (n >= 24)
        {
            var coarse = new float[n/3];
            var initial = new float[n/3];
            for (int i = 0; i < n/3; ++i) coarse[i] = BendAt(i*3, 3);
            SmoothLine(coarse, ds*3, margin, initial);
            for (int i = 0; i < n; ++i)
            {
                float t = (i%3)/3f;
                offsets[i] = (1-t)*initial[i/3] + t*initial[(i/3+1)%(n/3)];
            }
        }
        for (int i = 0; i < n; ++i) bend[i] = BendAt(i, 1);
        SmoothLine(bend, ds, margin, offsets);
        for (int i = 0; i < road.Length-1; ++i)
        {
            float s = road[i].Distance / ds;
            int k = Math.Min((int)s, n-1);
            float t = s-k, u = 1-t;
            // A narrow section may lie between knots of the periodic spline.
            float d = (u*u*u*offsets[(k+n-1)%n] + (4-6*t*t+3*t*t*t)*offsets[k]
                + (4-6*u*u+3*u*u*u)*offsets[(k+1)%n] + t*t*t*offsets[(k+2)%n]) / 6f;
            float limit = Available(road[i].Width);
            Positions[i] += Math.Clamp(d,-limit,limit) * Right(road[i].Tangent);
        }
        Positions[^1] = Positions[0];
        PlanSpeed();
        for (int i = 0; i < 2; ++i) Sectors[i] = SectorBoundary(layout, bend, ds, (i+1)*layout.Length/3f);

        float BendAt(int i, int stride)
        {
            var second = centers[(i+n-stride)%n] - centers[i] + (centers[(i+stride)%n] - centers[i]);
            return Vector2.Dot(second, normals[i]);
        }
    }

    static Vector2 Right(Vector2 t) => new(-t.Y, t.X);

    // Minimise weighted squared curvature along the entire loop. For a small lateral
    // offset d, curvature changes by d'' + k² d. Here bend = k * ds². Each coordinate
    // update accounts for the two neighbouring bends as well as the current one.
    static void SmoothLine(float[] bend, float ds, float[] margin, float[] offset)
    {
        int n = bend.Length;
        int stride = margin.Length / n;
        var diagonal = new float[n];
        var weight = new float[n];
        float straight = 0;
        for (int i = 2*n-1; i >= 0; --i)
        {
            int k = i % n;
            if (MathF.Abs(bend[k]) < ds*ds*.001f) straight += ds;
            else
            {
                // Penalise turning on corner exits feeding long straights. This lets
                // a linked entry tighten so the car can unwind steering earlier.
                float bonus = .95f * Math.Clamp((straight - 45f) / 170f, 0, 1);
                for (int h = 0; h < n && h*ds < 65f; ++h)
                {
                    int p = (k+n-h)%n;
                    if (bend[p]*bend[k] <= 0) break;
                    weight[p] = Math.Max(weight[p], bonus * (1f - h*ds / 65f));
                }
                straight = 0;
            }
        }
        for (int i = 0; i < n; ++i)
        {
            diagonal[i] = -2f + Math.Min(.5f, bend[i]*bend[i]/(ds*ds));
            weight[i] += 1f;
        }
        const float slew = .045f;
        for (int pass = 0; pass < 160; ++pass)
        {
            float change = 0;
            for (int j = 0; j < n; ++j)
            {
                int i = pass%2 == 0 ? j : n-1-j;
                int a = (i+n-1)%n, b = (i+1)%n;
                float lhs = weight[a] + weight[i]*diagonal[i]*diagonal[i] + weight[b] + 2*slew;
                float rhs = weight[a]*(bend[a] + offset[(a+n-1)%n] + diagonal[a]*offset[a])
                    + weight[i]*diagonal[i]*(bend[i] + offset[a] + offset[b])
                    + weight[b]*(bend[b] + offset[(b+1)%n] + diagonal[b]*offset[b])
                    - slew*(offset[a] + offset[b]);
                float old = offset[i];
                float limit = margin[i*stride];
                offset[i] = Math.Clamp(old + 1.55f*(-rhs/lhs-old), -limit, limit);
                change = Math.Max(change, MathF.Abs(offset[i]-old));
            }
            if (change < .0005f) break;
        }
    }

    void PlanSpeed()
    {
        int n = Positions.Length-1;
        var curvature = new float[n];
        var distance = new float[n];
        for (int i = 0; i < n; ++i)
        {
            distance[i] = Vector2.Distance(Positions[i], Positions[i+1]);
            // Curvature of the circumcircle through three points on the planned line.
            Vector2 a = Positions[i] - Positions[(i+n-3)%n];
            Vector2 b = Positions[(i+3)%n] - Positions[i];
            float denominator = a.Length() * b.Length() * (a+b).Length();
            float k = 2f * MathF.Abs(Vector2.Dot(Right(a), b)) / Math.Max(denominator, .0001f);
            curvature[i] = k;
            Speeds[i] = Math.Min(MaxSpeed*MaxSpeed, Lateral / Math.Max(.0001f, k));
        }
        // Work in v² so each step is 2*a*distance. Sweep through the seam repeatedly
        // to propagate braking and traction limits in both directions around the lap.
        for (int pass = 0; pass < 4; ++pass)
        {
            for (int i = n-1; i >= 0; --i)
            {
                int j = (i+1)%n;
                Speeds[i] = Math.Min(Speeds[i], Speeds[j] + 2*Brake*Grip(Speeds[j], curvature[j])*distance[i]);
            }
            for (int i = 0; i < n; ++i)
            {
                int j = (i+1)%n;
                Speeds[j] = Math.Min(Speeds[j], Speeds[i] + 2*Drive*Grip(Speeds[i], curvature[i])*distance[i]);
            }
        }
        for (int i = 0; i < n; ++i) Speeds[i] = MathF.Sqrt(Speeds[i]);
        Speeds[^1] = Speeds[0];
    }

    static float Grip(float speedSquared, float curvature)
    {
        float used = speedSquared * curvature / Lateral;
        return MathF.Sqrt(Math.Max(0, 1 - used*used));
    }

    static float SectorBoundary(Layout layout, float[] bend, float ds, float goal)
    {
        float result = goal, best = float.PositiveInfinity;
        int n = bend.Length;
        for (int i = 0; i < n; ++i)
        {
            float s = i*ds - layout.StartDistance;
            if (s < 0) s += layout.Length;
            float error = MathF.Abs(s-goal);
            if (error > layout.Length * .055f) continue;
            float turning = MathF.Abs(bend[(i+n-1)%n]) + MathF.Abs(bend[i]) + MathF.Abs(bend[(i+1)%n]);
            float cost = error + layout.Length * .06f * Math.Clamp(turning/(ds*ds*.01f), 0, 1);
            if (cost < best) { result = s; best = cost; }
        }
        return result;
    }
}

/// <summary>Shared grade-aware attack limits for the driver and editor. Speeds are m/s.</summary>
internal readonly record struct BrakeModel(float TopSpeed, float Grip, float Downforce, float Gravity)
{
    // Distinguish the unconstrained plateau from a real turn-in speed.
    private float CeilingSquared => TopSpeed*TopSpeed*1.6f;
    internal float Ceiling => MathF.Sqrt(CeilingSquared);

    // Solve v² / radius = mechanical grip + downforce * (v / top speed)²,
    // then work backwards from each apex to find the latest safe braking point.
    // On exit, let the actual powertrain determine how quickly the car can accelerate.
    public float[] AttackSpeeds(Layout layout, Vector2[] line, float? jumpCrest=null)
    {
        int n = line.Length - 1;
        var v2 = new float[n+1];
        var bend = new float[n];
        float top2 = TopSpeed * TopSpeed;
        for (int i = 0; i < n; ++i)
        {
            Vector2 a = line[i] - line[(i+n-4)%n], b = line[(i+4)%n] - line[i];
            float denominator = a.Length()*b.Length()*(a+b).Length();
            float cross = Vector2.Dot(new(-a.Y,a.X),b);
            bend[i] = 2*Math.Abs(cross)/Math.Max(.0001f,denominator);
            // Apply the powertrain speed limit only after tyre and driver margins.
            // Otherwise a cautious apex target also throttles the car on every straight.
            v2[i] = Math.Min(CeilingSquared, Grip / Math.Max(.0001f, bend[i] - Downforce/top2));
            // Follow the height of the proposed line on a changing crossfall.
            // Over a crest the available normal acceleration loses v² / R.
            float bank = layout.Road[i].Banking;
            float crest=0;
            int prev=(i+n-4)%n,next=(i+4)%n;
            var road=layout.Road;
            if(bank!=0 || road[prev].Banking!=0 || road[next].Banking!=0 ||
               road[i].Height!=road[prev].Height || road[i].Height!=road[next].Height)
            {
                float Height(int j)
                {
                    ref readonly var s=ref road[j];
                    return s.HeightAtOffset(Vector2.Dot(line[j]-s.Position,new(-s.Tangent.Y,s.Tangent.X)));
                }
                float da=a.Length(),db=b.Length(),z=Height(i);
                if(da>1 && db>1)
                    crest=Math.Max(0,2*((z-Height(prev))/da-(Height(next)-z)/db)/(da+db));
            }
            if (bank != 0)
            {
                // In the plane of the road, lateral tyre effort is
                // a cos(bank) - g sin(bank). The normal load increases by
                // a sin(bank). Carry the result back through the braking zone.
                var (sin,cos) = MathF.SinCos(bank * Math.Sign(cross) * (MathF.PI / 180));
                bend[i] = bend[i]*(cos - Grip / Gravity * sin)+crest*cos*Grip/Gravity;
                float supported = (Grip * cos + Gravity * sin) / Math.Max(.0001f, bend[i] - Downforce / top2);
                v2[i] = Math.Min(Math.Min(CeilingSquared, v2[i]*1.24f), supported);
            }
            // Only a committed jump can release the tyres at its marked crest.
            // Keep the ordinary corner and downhill braking limits.
            else if(crest>0 && !(jumpCrest is float station &&
                Math.Abs(MathF.IEEERemainder(road[i].Distance-station,layout.Length))<10))
            {
                bend[i]+=crest*Grip/Gravity;
                v2[i]=Math.Min(v2[i],Grip/Math.Max(.0001f,bend[i]-Downforce/top2));
            }
        }
        for (int pass = 0; pass < 2; ++pass)
        for (int i = n-1; i >= 0; --i)
        {
            int j = (i+1)%n;
            float grip = Grip + Downforce*Math.Min(1,v2[j]/top2);
            float turn = bend[j]*v2[j]/grip;
            float slope = layout.Road[i].Grade;
            float decel = grip*.85f*MathF.Sqrt(Math.Max(.05f,1-turn*turn))
                        + Gravity*slope/MathF.Sqrt(1+slope*slope);
            v2[i] = Math.Min(v2[i], v2[j] + 2*Math.Max(1,decel)*Vector2.Distance(line[i],line[j]));
        }
        for (int i = 0; i < n; ++i) v2[i] = MathF.Sqrt(v2[i]);
        v2[n] = v2[0];
        return v2;
    }

    // The AI accelerates using the live powertrain. For the editor, approximate
    // the same acceleration on warm tyres with half a tank and no wind.
    public float[] Estimate(Layout layout, Vector2[] line, float power, float maxForce, float mass)
    {
        float[] speed = AttackSpeeds(layout, line);
        int n = line.Length - 1;
        for (int pass = 0; pass < 2; ++pass)
        for (int i = 0; i < n; ++i)
        {
            int j = (i+1)%n;
            float v = Math.Min(TopSpeed, speed[i]);
            float drive = Math.Min(maxForce, power / Math.Max(1f, v)) / mass;
            float drag = power * v * v / (mass * TopSpeed * TopSpeed * TopSpeed) + .16f;
            float slope = layout.Road[i].Grade;
            float acceleration = Math.Min(drive,Grip+Downforce*v*v/(TopSpeed*TopSpeed)) - drag
                - Gravity*slope/MathF.Sqrt(1+slope*slope);
            float v2 = v*v + 2*acceleration*Vector2.Distance(line[i],line[j]);
            speed[j] = Math.Min(speed[j], Math.Min(TopSpeed, MathF.Sqrt(Math.Max(1,v2))));
        }
        speed[n] = speed[0];
        return speed;
    }

    /// <summary>Locate the onset of the braking zone feeding a selected apex.
    /// Ignore small speed changes from coasting on slopes and sampling noise.</summary>
    public static int BrakePoint(Layout layout, float[] speed, int apex)
    {
        int n = speed.Length-1;
        int peak = apex % n;
        float gain = 0, distance = 0, gap = 0;
        for (int k = 1; k < n; ++k)
        {
            int i = (apex+n-k)%n;
            float ds = layout.Road[i+1].Distance-layout.Road[i].Distance;
            distance += ds;
            if (distance > 450 || distance > layout.Length*.5f) break;
            float decel = (speed[i]*speed[i] - speed[i+1]*speed[i+1]) / Math.Max(.001f, 2*ds);
            if (decel > 2)
            {
                gap = 0;
                peak = i;
                gain = speed[peak] - speed[apex];
            }
            else if ((gap += ds) > (gain > 2 ? 10 : 55)) break;
        }
        return gain > 2 ? peak : -1;
    }
}
