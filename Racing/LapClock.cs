using System;
using System.Globalization;

namespace TrackLab;

internal enum TimingResult { None, Fastest, Personal, Equal, Slower }

// Keep sub-millisecond timing in the simulation and records. At presentation
// time, only count elapsed whole milliseconds, including across minute gates.
internal static class LapClock
{
    // Compare before updating the two session columns. Saved personal records
    // from other sessions and sub-millisecond differences do not set the colour.
    internal static TimingResult Compare(float time,float personal,float rival)
    {
        if(!(time is >0 and <86400)) return TimingResult.None;
        long value=Milliseconds(time);
        long own=personal>0?Milliseconds(personal):long.MaxValue;
        long other=rival>0?Milliseconds(rival):long.MaxValue;
        if(value<Math.Min(own,other)) return TimingResult.Fastest;
        if(value==own || value==other && other<own) return TimingResult.Equal;
        if(own==long.MaxValue) return TimingResult.None;
        return value<own?TimingResult.Personal:TimingResult.Slower;
    }

    internal static long Milliseconds(float seconds) =>
        TimeSpan.FromSeconds(seconds).Ticks / TimeSpan.TicksPerMillisecond;

    internal static string Seconds(float seconds) => DecimalSeconds(Milliseconds(seconds));

    // Subtract the two readings, not the unrounded simulation values. A
    // difference hidden on the tower must not produce a visible 0.001 s gain.
    internal static string Gain(float baseline, float lap) =>
        DecimalSeconds(Milliseconds(baseline) - Milliseconds(lap));

    static string DecimalSeconds(long ms) =>
        (ms / 1000m).ToString("0.000", CultureInfo.InvariantCulture);

    internal static string Label(float seconds)
    {
        if (seconds <= 0) return "–:––.–––";
        long ms = Milliseconds(seconds);
        return FormattableString.Invariant($"{ms / 60000}:{ms / 1000 % 60:00}.{ms % 1000:000}");
    }
}
