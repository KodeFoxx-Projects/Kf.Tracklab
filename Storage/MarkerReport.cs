using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TrackLab;

/// <summary>Local F8 preview. Emit only known tokens and bounded numbers.
/// Never interpolate a free-form event, circuit name, path or stack trace.</summary>
internal static class MarkerReport
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    static readonly Regex Session = new(
        @" · (Formula|GT|Truck|Clio ?Cup|M2 ?CS) · model [0-9]+ · livery [0-9]+ · (Long run|Push lap|Qualifying) · (?:AI|manual) · ",
        RegexOptions.RightToLeft);
    static string ClassName(Match session) => session.Groups[1].Value switch
    {
        "ClioCup" => "Clio Cup",
        "M2CS" => "M2 CS",
        var known => known
    };
    // Older samples omit the FPS range or the entire histogram. Keep the
    // report's range based on window averages across all three formats.
    static readonly Regex Sample = new(
        @"^fps=([0-9]{1,5}\.[0-9]) " +
        @"(?:(?:minFps=[0-9]{1,5}\.[0-9] maxFps=[0-9]{1,5}\.[0-9] )?p95Ms=[0-9]{1,3} p99Ms=[0-9]{1,3} )?" +
        @"maxFrameMs=([0-9]{1,8}) framesOver50ms=([0-9]{1,7})(?: |$)");
    static readonly Regex Stall = new(@"^Frame ([0-9]{1,8}) ms(?: |$)");

    public static string? Preview(string? path, LogEntry[] tail, LogEntry marker)
    {
        if (marker.Kind != "marker") return null;
        // Prefer disk to recover build and run plan. A live log may have
        // reached its byte ceiling, in which case use the live entries alone.
        if (path != null && Create(RunLog.ReadForReport(path),marker) is string full)
            return full;
        return Create(tail,marker);
    }

    static string? Create(LogEntry[] entries, LogEntry marker)
    {
        int index = Array.LastIndexOf(entries,marker);
        if (index < 0 || marker.Ms < 0) return null;
        int start = index, end = index;
        static bool Boundary(string kind) => kind is "session" or "end" or "startup" or "exit";
        while (start > 0 && !Boundary(entries[start-1].Kind)) --start;
        while (end+1 < entries.Length && !Boundary(entries[end+1].Kind)) ++end;
        string build = "unknown";
        for (int i = start-1; i >= 0; --i)
        {
            if (entries[i].Kind == "exit") break;
            if (entries[i].Kind != "startup") continue;
            build = Token(entries[i].Message,@"\(([0-9]{1,2}\.[0-9]{1,2}-[0-9]{8}\.[0-9]{6})\)");
            break;
        }

        var lines = new List<string>(11);
        string number = Token(marker.Message,@"^#([0-9]{1,7}) · ");
        lines.Add($"TrackLab {build}   /   Marker #{number}");
        lines.Add("Window   /   Up to 20 s before and 5 s after");
        string driver = Token(marker.Message,@"^#[0-9]+ · driver=(AI|manual) ");
        if (driver != "unknown")
        {
            if (start > 0 && entries[start-1].Kind == "session" &&
                Session.Match(entries[start-1].Message) is { Success: true } stint)
                lines.Add($"{ClassName(stint)}   /   {stint.Groups[2].Value}   /   {driver}");
            else lines.Add($"Driving   /   {driver}");
            string camera = Token(marker.Message,@" camera=(Chase|Aerial|Director|Circuit) ");
            string order = Token(marker.Message,@" order=(Plan|Push|Conserve|Qualifying)(?: |$)");
            string speed = Token(marker.Message,@" km/h=([0-9]{1,3})(?: |$)");
            string tyres = Token(marker.Message,@" tyreC=(-?[0-9]{1,3})(?: |$)");
            lines.Add($"Camera {camera}   /   Pace order {order}");
            lines.Add($"{speed} km/h   /   Tyres {tyres} °C");
        }
        else lines.Add("View   /   "+Token(marker.Message,@"^#[0-9]+ · (intro|menu|Plan|Orbit|Lap) · "));

        double low = double.MaxValue, high = 0;
        int stalls = 0, longest = 0, warnings = 0, errors = 0;
        string? lastError = null, lastWarning = null;
        for (int i = start; i <= end; ++i)
        {
            var entry = entries[i];
            long delta = entry.Ms-marker.Ms;
            if (delta is < -20000 or > 5000) continue;
            switch (entry.Kind)
            {
                case "sample" when Sample.Match(entry.Message) is { Success: true } sample:
                    double fps = double.Parse(sample.Groups[1].Value,Invariant);
                    low = Math.Min(low,fps);
                    high = Math.Max(high,fps);
                    longest = Math.Max(longest,int.Parse(sample.Groups[2].Value,Invariant));
                    break;
                case "stall" when Stall.Match(entry.Message) is { Success: true } stall:
                    ++stalls;
                    longest = Math.Max(longest,int.Parse(stall.Groups[1].Value,Invariant));
                    break;
                case "error" or "exception" or "fatal" or "crash":
                    ++errors;
                    lastError = Diagnostic(entry,delta);
                    break;
                case "warning":
                    ++warnings;
                    lastWarning = Diagnostic(entry,delta);
                    break;
            }
        }
        lines.Add(low > high ? "FPS   /   No sample" :
            FormattableString.Invariant($"FPS   /   {low:F1}–{high:F1}"));
        string worst = longest == 0 ? "unknown" : longest.ToString(Invariant)+" ms";
        lines.Add($"Logged stalls {stalls}   /   Longest frame {worst}");
        lines.Add($"Errors {errors}   /   Warnings {warnings}");
        if (lastError != null) lines.Add("Last error   /   "+lastError);
        if (lastWarning != null) lines.Add("Last warning   /   "+lastWarning);
        return string.Join('\n',lines);
    }

    // All stints in the selected launch share a single, opt-in playtest
    // summary. Count known events only. Never copy a track or player name.
    internal static string Playtest(string? path,LogEntry[] tail)
    {
        var saved=path==null ? Array.Empty<LogEntry>() : RunLog.ReadForReport(path);
        var events=saved.Length>0 && (tail.Length==0 || saved[^1].Ms>=tail[^1].Ms)?saved:tail;
        string build="unknown";
        int stints=0,formula=0,gt=0,truck=0,clio=0,m2=0,takeovers=0,handbacks=0,pits=0,disconnects=0;
        int manual=0,ai=0,limits=0,markers=0,errors=0,warnings=0,stalls=0;
        int accepted=0,tried=0;
        bool startup=false;
        foreach(var e in events)
        {
            switch(e.Kind)
            {
                case "startup":
                    startup=true;
                    build=Token(e.Message,@"\(([0-9]{1,2}\.[0-9]{1,2}-[0-9]{8}\.[0-9]{6})\)");
                    break;
                case "session":
                    stints++;
                    switch(ClassName(Session.Match(e.Message)))
                    {
                        case "Formula": formula++; break;
                        case "GT": gt++; break;
                        case "Truck": truck++; break;
                        case "Clio Cup": clio++; break;
                        case "M2 CS": m2++; break;
                    }
                    break;
                case "driver":
                    if(e.Message.StartsWith("Controller disconnected",StringComparison.Ordinal)) disconnects++;
                    if(e.Message.StartsWith("driver=manual ",StringComparison.Ordinal) && e.Message.Contains(" source=pad-")) takeovers++;
                    if(e.Message.StartsWith("driver=AI ",StringComparison.Ordinal) && e.Message.Contains(" source=")) handbacks++;
                    break;
                case "sector":
                    if(e.Message.EndsWith("driver=manual",StringComparison.Ordinal)) manual++;
                    if(e.Message.EndsWith("driver=AI",StringComparison.Ordinal)) ai++;
                    break;
                case "pit" when e.Message.StartsWith("Box requested · source=pad-button",StringComparison.Ordinal): pits++; break;
                case "briefing":
                    if(e.Message.StartsWith("Track limits · Lap ",StringComparison.Ordinal)) limits++;
                    var test=Regex.Match(e.Message,@"^Simulated AI · ([0-9]{1,3}) of ([0-9]{1,3}) lines adopted ");
                    if(test.Success)
                    {
                        accepted+=int.Parse(test.Groups[1].Value,Invariant);
                        tried+=int.Parse(test.Groups[2].Value,Invariant);
                    }
                    break;
                case "marker": markers++; break;
                case "error" or "exception" or "fatal" or "crash": errors++; break;
                case "warning": warnings++; break;
                case "stall": stalls++; break;
            }
        }
        string scope=startup?"Launch snapshot":"Recent events only";
        return string.Join('\n',
            $"TrackLab {build}   /   {scope}",
            $"Sessions {stints}   /   Formula {formula}   GT {gt}   Truck {truck}   Clio Cup {clio}   M2 CS {m2}",
            $"Pad takeovers {takeovers}   /   Handbacks to AI {handbacks}",
            $"Pad pit calls {pits}   /   Disconnect pauses {disconnects}",
            $"Sector crossings   /   You {manual}   AI {ai}",
            $"Private AI tests   /   {accepted} adopted from {tried} trials",
            $"Track limits {limits}   /   F8 markers {markers}",
            $"Errors {errors}   /   Warnings {warnings}   /   Stalls {stalls}");
    }

    static string Token(string source,string pattern) =>
        Regex.Match(source,pattern) is { Success: true } match ? match.Groups[1].Value : "unknown";

    static string Diagnostic(LogEntry entry,long delta)
    {
        string message = entry.Message;
        string category = entry.Kind switch
        {
            "fatal" => "Fatal",
            "crash" => "Crash",
            _ when message.StartsWith("Check stationary AI",StringComparison.Ordinal) => "Stationary AI",
            _ when message.StartsWith("Managed ",StringComparison.Ordinal) => "Managed exception",
            _ when message.Contains("shader",StringComparison.OrdinalIgnoreCase) => "Shader",
            _ when message.Contains("audio",StringComparison.OrdinalIgnoreCase) => "Audio",
            _ when message.Contains("render",StringComparison.OrdinalIgnoreCase) => "Renderer",
            _ when message.StartsWith("Godot ",StringComparison.Ordinal) => "Engine",
            _ => "Other"
        };
        return FormattableString.Invariant($"{category} ({delta/1000.0:+0.0;-0.0;0.0} s)");
    }
}
