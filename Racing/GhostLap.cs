using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using V = System.Numerics.Vector2;

namespace TrackLab;

// Keep the 0.1 aggregate for loading old profiles and the overall session
// summary. A 0.1 record carries no evidence of who was driving.
internal sealed class LapRecords
{
    public float[] Best { get; set; } = new float[4];
    public float[] Learned { get; set; } = [];
    public float[][]? ByOwner { get; set; }
    // Same setup key, solo owners only. Compare the times displayed on the tower.
    internal (float SpeedDelta,long LeadMs)? SoloPace()
    {
        if(ByOwner is not {Length:4} rows) return null;
        long ai=LapClock.Milliseconds(rows[1][0]),human=LapClock.Milliseconds(rows[2][0]);
        if(ai<=0 || human<=0) return null;
        return ((human-ai)/(float)ai,human-ai);
    }

    public byte[]? Ghost { get; set; }
    // At most one replay per layout/class/weather. Older versions only read
    // Ghost, so never put a slower reference in that official slot.
    public byte[]? PracticeGhost { get; set; }

    internal GhostLap? Replay(float length)
    {
        float best=ByOwner![2][0];
        if(best<=0) return null;
        if(GhostLap.Decode(Ghost,length,best) is {} official) return official;
        var fallback=GhostLap.Decode(PracticeGhost,length);
        return fallback?.Seconds>best ? fallback : null;
    }

    internal void SaveReplay(GhostLap? lap)
    {
        float best=ByOwner![2][0];
        Ghost=best>0 && lap?.Seconds==best ? lap.Encode() : null;
        PracticeGhost=best>0 && lap?.Seconds>best ? lap.Encode() : null;
    }

    internal static string Key(Circuit track, Layout layout, CarClass carClass)
    {
        // Preserve the exact historic bytes for normal circuits. Antwerp has a
        // different collision envelope and paved shoulders on identical geometry.
        int version=track.VenueId==Antwerp.Id ? 2 : 1;
        var design=new { version, track.Width, track.Points,
            track.Forest, track.AutoKerbs, layout.PitSide, layout.PitSegment, carClass };
        // Only a changed surface gets a new identity. Existing ghosts, clips
        // and line lessons on unedited roads must still resolve to their old key.
        var key=track.Paving==RoadFinish.Auto && track.PatchSeed==0
            ? JsonSerializer.SerializeToUtf8Bytes(design)
            : JsonSerializer.SerializeToUtf8Bytes(new { design, track.Paving, track.PatchSeed });
        if(track.DirtCourse) key=JsonSerializer.SerializeToUtf8Bytes(new { key, track.DirtCourse });
        if(track.StartDistance.HasValue || track.PitEntryDistance.HasValue)
            key=JsonSerializer.SerializeToUtf8Bytes(new { key, track.StartDistance, track.PitEntryDistance, track.PitExitDistance });
        // Venue rules can change grip and protection on identical road knots.
        // Explicit paint overrides the template finish. Auto defaults to asphalt.
        var finish=track.Paving==RoadFinish.Auto ? track.VenuePaving : RoadFinish.Auto;
        if(finish==RoadFinish.Asphalt) finish=RoadFinish.Auto;
        if(track.VenueId!=null || finish!=RoadFinish.Auto)
            key=JsonSerializer.SerializeToUtf8Bytes(new { key, track.VenueId, finish });
        if(RoadPaving.UsesRepairs(track))
            key=JsonSerializer.SerializeToUtf8Bytes(new { key,repairVersion=2 });
        // An edited layout can have the same knots but different closed-road gates.
        if(track.Speedway!=SpeedwayRoute.None && track.Speedway!=track.LegacySpeedway())
            key=JsonSerializer.SerializeToUtf8Bytes(new { key, track.Speedway });
        if(track.Land is { Hills: >0 } land)
            key=JsonSerializer.SerializeToUtf8Bytes(new { key, land.Version, land.Seed, land.Hills, ridge=land.Preset==LandPreset.Ridge });
        if(track.Sculpt is {Count: >0})
            key=JsonSerializer.SerializeToUtf8Bytes(new { key,track.Sculpt });
        // The protection planner clips walls against placed objects and river
        // banks even away from bridges. Generated dressing has no such effect.
        if(track.Props is {Count: >0} || track.Rivers is {Count: >0})
            key=JsonSerializer.SerializeToUtf8Bytes(new {
                key, props=track.Props?.ConvertAll(p=>p with {TreeVariant=null})??[], rivers=track.Rivers??[]
            });
        return Convert.ToHexString(SHA256.HashData(key));
    }

    internal bool Prepare()
    {
        static bool Valid(float[] row) => row is { Length: 4 } && Array.TrueForAll(row, t => t is >= 0 and < 86400);
        if (!Valid(Best) || Learned == null) return false;
        ByOwner ??= [(float[])Best.Clone(), new float[4], new float[4], new float[4]];
        return ByOwner.Length == 4 && Array.TrueForAll(ByOwner, Valid);
    }

    // Ownership is the OR of all timed physics steps. Both bits means assisted.
    internal bool Record(int owners, bool valid, float lap, float[] sectors)
    {
        if (!valid || owners is < 1 or > 3 || lap is not (> 0 and < 86400) || sectors.Length != 3 ||
            !Array.TrueForAll(sectors, t => t is > 0 and < 86400)) return false;
        var row = ByOwner![owners];
        bool improved = row[0] == 0 || lap < row[0];
        if (improved) row[0] = lap;
        for (int i = 0; i < 3; ++i)
            if (row[i+1] == 0 || sectors[i] < row[i+1]) row[i+1] = sectors[i];
        return improved;
    }
}

internal readonly record struct GhostPose(float Time, float Metres, V Position, float Yaw)
{
    internal V Heading => new(MathF.Cos(Yaw), MathF.Sin(Yaw));
    internal static GhostPose Between(GhostPose a, GhostPose b, float t)
    {
        float angle = MathF.IEEERemainder(b.Yaw - a.Yaw, MathF.Tau);
        return new(a.Time + (b.Time - a.Time) * t, a.Metres + (b.Metres - a.Metres) * t,
            V.Lerp(a.Position, b.Position, t), a.Yaw + angle * t);
    }
}

// One 20-byte pose every 100 ms. Time drives the car, distance drives
// the delta. Both include the exact two timing gates with no lap wrap.
internal sealed class GhostLap
{
    const int MaxSamples = 16384, Stride = 20;
    internal const int MaxBytes=MaxSamples*Stride;
    readonly List<GhostPose> _poses = new();
    public float Seconds=>_poses[^1].Time;
    public bool Append(GhostPose p)
    {
        if (_poses.Count >= MaxSamples || !float.IsFinite(p.Time) || !float.IsFinite(p.Metres) ||
            !float.IsFinite(p.Yaw) || Math.Abs(p.Yaw) > 10 || !(Math.Abs(p.Position.X) < 20000) ||
            !(Math.Abs(p.Position.Y) < 20000)) return false;
        if (_poses.Count == 0)
        {
            if (p.Time != 0 || p.Metres != 0) return false;
        }
        else
        {
            var last = _poses[^1];
            if (p.Time <= last.Time || p.Metres < last.Metres) return false;
        }
        _poses.Add(p);
        return true;
    }

    public GhostPose AtTime(float time) => Seek(time, false);
    public float AtDistance(float distance) => Seek(distance, true).Time;
    GhostPose Seek(float value, bool metres)
    {
        float Axis(int i) => metres ? _poses[i].Metres : _poses[i].Time;
        int lo = 0, hi = _poses.Count - 1;
        if (value <= Axis(lo)) return _poses[lo];
        if (value >= Axis(hi)) return _poses[hi];
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (Axis(mid) < value) lo = mid;
            else hi = mid;
        }
        return GhostPose.Between(_poses[lo], _poses[hi], (value - Axis(lo)) / (Axis(hi) - Axis(lo)));
    }

    public byte[] Encode()
    {
        using var stream = new MemoryStream(Stride * _poses.Count);
        using var writer = new BinaryWriter(stream);
        foreach (var p in _poses)
        {
            writer.Write(p.Time);
            writer.Write(p.Metres);
            writer.Write(p.Position.X);
            writer.Write(p.Position.Y);
            writer.Write(p.Yaw);
        }
        return stream.ToArray();
    }

    public static GhostLap? Decode(byte[]? data, float length, float? time=null)
    {
        if (data == null || data.Length < 2 * Stride || data.Length > MaxSamples * Stride || data.Length % Stride != 0)
            return null;
        using var stream = new MemoryStream(data);
        using var reader = new BinaryReader(stream);
        var lap = new GhostLap();
        while (stream.Position < stream.Length)
            if (!lap.Append(new(reader.ReadSingle(), reader.ReadSingle(),
                new(reader.ReadSingle(), reader.ReadSingle()), reader.ReadSingle()))) return null;
        var last = lap._poses[^1];
        return last.Time<86400 && last.Metres>0 && (length==0 || Math.Abs(last.Metres-length)<.01f) &&
            (!time.HasValue || last.Time==time.Value) ? lap : null;
    }
}

internal sealed class GhostRecorder
{
    GhostPose previousGhostPose;
    GhostLap? ghostRecording;
    int ghostLap = -1;
    float nextGhostSample;
    public GhostLap? Candidate { get; private set; }
    public bool Recording => ghostRecording != null;

    public void Reset()
    {
        Candidate = ghostRecording = null;
        ghostLap = -1;
    }

    // One fixed-step sample just before the ownership bits are cleared.
    // Use the clock's sub-tick residual to pin both poses to the actual stripe.
    public void Step(HotLap race, float length, float dt)
    {
        if (race.IsPractice) return;
        var current = new GhostPose(race.LapTime, race.Progress, race.Position,
            MathF.Atan2(race.Forward.Y, race.Forward.X));
        if (race.Lap != ghostLap)
        {
            Candidate = null;
            bool crossing = race.Lap > 0 && race.Lap == ghostLap + 1 && race.LapTime <= dt;
            if (crossing)
            {
                var gate = GhostPose.Between(previousGhostPose, current, 1 - race.LapTime / dt);
                if (!race.AutoDrive && race.LastCrossingTimed && ghostRecording != null &&
                    ghostRecording.Append(gate with { Time = race.LastLap, Metres = length }))
                    Candidate = ghostRecording;
                ghostRecording = null;
                if (!race.AutoDrive && race.FlyingLap && race.LapValid && !race.PitRequested &&
                    !race.NeedsRecovery && !race.StagingCrash && race.Damage==0)
                {
                    ghostRecording = new();
                    ghostRecording.Append(gate with { Time = 0, Metres = 0 });
                    nextGhostSample = .1f;
                }
            }
            else ghostRecording = null;
            ghostLap = race.Lap;
        }
        else if (ghostRecording != null)
        {
            if (race.AutoDrive || !race.FlyingLap || !race.LapValid || race.PitRequested ||
                race.NeedsRecovery || race.StagingCrash || race.Damage > 0)
                ghostRecording = null;
            else if (race.LapTime >= nextGhostSample)
            {
                if (!ghostRecording.Append(current)) ghostRecording = null;
                nextGhostSample += .1f;
            }
        }
        previousGhostPose = current;
    }
}
