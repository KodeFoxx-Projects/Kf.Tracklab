using System;
using System.Globalization;

namespace TrackLab;

// Keep sub-millisecond timing in the simulation and records. At presentation
// time, only count elapsed whole milliseconds, including across minute gates.
internal static class LapClock
{
    internal static long Milliseconds(float seconds) =>
        TimeSpan.FromSeconds(seconds).Ticks / TimeSpan.TicksPerMillisecond;

    internal static string Seconds(float seconds) =>
        (Milliseconds(seconds) / 1000m).ToString("0.000", CultureInfo.InvariantCulture);

    internal static string Label(float seconds)
    {
        if (seconds <= 0) return "–:––.–––";
        long ms = Milliseconds(seconds);
        return FormattableString.Invariant($"{ms / 60000}:{ms / 1000 % 60:00}.{ms % 1000:000}");
    }
}
