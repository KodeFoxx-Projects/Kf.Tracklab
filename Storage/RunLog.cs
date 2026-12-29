using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TrackLab;

public readonly record struct LogEntry(long Ms, string Kind, string Message)
{
    internal const string LabPrefix = "Scene lab · ";
    internal bool IsLabMark => Kind == "frame-time" && Message.StartsWith(LabPrefix, StringComparison.Ordinal);
    internal bool IsMark => Kind == "marker" || IsLabMark;
}

/// <summary>One local, append-only playtest log per launch. Logging is best effort.</summary>
public sealed class RunLog : IDisposable
{
    private const int Capacity = 500;
    private const int MaxBytes = 4 * 1024 * 1024;
    private const int MarkerReserve = 64 * 1024, ErrorReserve = 64 * 1024, ExitReserve = 512;
    private static readonly Regex OwnName = new(
        @"\Atracklab-[0-9]{8}T[0-9]{6}\.[0-9]{7}Z-[0-9a-f]{32}\.jsonl\z");
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string ForwardHome = Home.Replace('\\', '/');
    private static readonly string EscapedHome = Home.Replace("\\", "\\\\");
    private readonly object _gate = new();
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private readonly Queue<LogEntry> _entries = new(Capacity);
    private readonly string? _directory;
    private long _revision;
    private bool _disposed;
    private FileStream? _file;
    private readonly bool _deferSamples;
    private readonly Queue<(DateTime utc, LogEntry entry)> _pending = new();
    private readonly object _sink = new();
    private bool _scheduled;
    private bool _routineFull;
    private volatile bool _failed;
    internal bool Failed => _failed;

    // The test stream can model a slow or failing device without touching
    // permissions or requiring a particular operating system.
    internal RunLog(FileStream file)
    {
        _file = file;
        FilePath = file.Name;
        _deferSamples = true;
    }

    public string? FilePath { get; }
    public long Revision => Interlocked.Read(ref _revision);

    /// <summary>Most recent events, oldest first. Poll Revision before taking another copy.</summary>
    public LogEntry[] Snapshot()
    {
        lock (_gate) return _entries.ToArray();
    }

    readonly ReadableRunLog? report;
    readonly string? preferredReports;
    public string? ReportPath => report is {Available:true}?report.FilePath:null;

    // Archive names are the same UTC launch stamp and GUID as the raw
    // log, even after an interrupted exit. Never create or rewrite an old
    // report here. Older versions only have the authoritative JSONL file.
    internal string? ArchiveReport(string raw)
    {
        if (preferredReports==null || _directory==null || Path.GetDirectoryName(raw)!=_directory || !IsRun(raw))
            return null;
        return ReadableRunLog.Find(Path.GetDirectoryName(_directory)!,preferredReports,raw);
    }

    public RunLog(string profile, string? reportDirectory = null, bool deferSamples = false)
    {
        _deferSamples = deferSamples;
        preferredReports=reportDirectory;
        try
        {
            string directory = _directory = Path.Combine(profile, "runs");
            Directory.CreateDirectory(directory);
            string utc = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss.fffffff'Z'", CultureInfo.InvariantCulture);
            string path = Path.Combine(directory, $"tracklab-{utc}-{Guid.NewGuid():N}.jsonl");
            _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            FilePath = path;
            if (reportDirectory != null)
                report = ReadableRunLog.Open(profile, reportDirectory, path);
            // Keep this launch plus the 19 most recent earlier launches. Ignore unrelated files.
            var old = Directory.EnumerateFiles(directory, "tracklab-*.jsonl")
                .Where(f => f != path && OwnName.IsMatch(Path.GetFileName(f)))
                .OrderDescending(StringComparer.Ordinal).Skip(19);
            foreach (string previous in old)
            {
                try
                {
                    if ((File.GetAttributes(previous) & FileAttributes.ReparsePoint) != 0) continue;
                    // Skip files still open in another instance of the game.
                    using (File.Open(previous, FileMode.Open, FileAccess.Read, FileShare.None)) { }
                    File.Delete(previous);
                }
                catch (Exception ex) when (FileError(ex)) { }
            }
        }
        catch (Exception ex) when (FileError(ex)) { _failed = _file is null; }
    }

    /// <summary>Run filenames carry UTC launch timestamps. Modification time can change during play.</summary>
    public string[] PreviousRuns()
    {
        if (_directory == null) return [];
        try
        {
            return Directory.EnumerateFiles(_directory, "tracklab-*.jsonl")
                .Where(path => path != FilePath && IsRun(path))
                .OrderDescending(StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (FileError(ex)) { return []; }
    }

    private static bool IsRun(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return OwnName.IsMatch(file.Name) && file.Exists &&
                (file.Attributes & FileAttributes.ReparsePoint) == 0 && file.Length <= MaxBytes;
        }
        catch (Exception ex) when (FileError(ex)) { return false; }
    }

    /// <summary>Scan a bounded snapshot backwards to parse at most the last 500 valid records.</summary>
    public static LogEntry[] ReadRecent(string path) => Read(path,Capacity);

    // On explicit preview only. The session header can be much older than
    // the 500-event live tail. Reuse the same 4 MiB limit and record checks.
    internal static LogEntry[] ReadForReport(string path) => Read(path,int.MaxValue);

    private static LogEntry[] Read(string path,int limit)
    {
        if (!IsRun(path)) return [];
        try
        {
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = file.Length;
            if (length is <= 0 or > MaxBytes) return [];
            var bytes = new byte[(int)length];
            int count = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            ReadOnlyMemory<byte> data = bytes.AsMemory(0, count);
            var result = new List<LogEntry>(Capacity);
            while (!data.IsEmpty && result.Count < limit)
            {
                int split = data.Span.LastIndexOf((byte)'\n');
                var line = data[(split+1)..];
                data = split < 0 ? default : data[..split];
                if (line.Length is < 40 or > 8192) continue;
                try
                {
                    using var document = JsonDocument.Parse(line);
                    var item = document.RootElement;
                    if (item.ValueKind != JsonValueKind.Object ||
                        !item.TryGetProperty("utc", out var utc) || utc.ValueKind != JsonValueKind.String ||
                        !utc.TryGetDateTime(out _) ||
                        !item.TryGetProperty("ms", out var time) || time.ValueKind != JsonValueKind.Number ||
                        !time.TryGetInt64(out long ms) || ms < 0 ||
                        !item.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String ||
                        !item.TryGetProperty("message", out var text) || text.ValueKind != JsonValueKind.String)
                        continue;
                    result.Add(new(ms, Clean(kind.GetString()!, 48), Clean(text.GetString()!, 1024)));
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                { /* Skip individual malformed or incomplete lines, preserving earlier events. */ }
            }
            result.Reverse();
            return result.ToArray();
        }
        catch (Exception ex) when (FileError(ex)) { return []; }
    }

    public void Write(string kind, string message)
    {
        lock (_gate) Append(kind, message);
    }

    public bool TryMark(string message)
    {
        lock (_gate) return Append("marker", message);
    }

    // Lab samples share the F8 reserve but stay on the frame-time FIFO.
    // Success means accepted for writing, not necessarily on disk yet.
    internal bool TryLabMark(string message)
    {
        lock (_gate) return Append("frame-time", LogEntry.LabPrefix + message);
    }

    private bool Append(string kind, string message, bool closing = false)
    {
        if (_disposed) return false;
        long ms = _elapsed.ElapsedMilliseconds;
        kind = Clean(kind, 48);
        message = Clean(message, 1024);
        if (_entries.Count == Capacity) _entries.Dequeue();
        var entry = new LogEntry(ms, kind, message);
        var utc = DateTime.UtcNow;
        _entries.Enqueue(entry);
        Interlocked.Increment(ref _revision);
        if (_deferSamples && !_failed && CanDefer(entry))
        {
            lock (_pending)
            {
                if (_pending.Count < 64)
                {
                    _pending.Enqueue((utc, entry));
                    if (!_scheduled)
                    {
                        _scheduled = true;
                        _ = Task.Run(() => Drain(background: true));
                    }
                    return true;
                }
            }
        }
        // All other events, a full queue and shutdown are ordered barriers.
        // Producers hold _gate, but the worker never takes that lock.
        Drain();
        return Persist(utc, entry, closing);
    }

    // Keep a pit release or incident and its camera and phase changes on
    // the same FIFO. A synchronous handoff would wait for all preceding rows.
    // Application crashes, errors and explicit markers still drain the queue.
    private static bool CanDefer(LogEntry entry) => entry.Kind switch
    {
        "briefing" or "pit" or "camera" or "stunt" or "impact" or "flag" or "board" or "driver-error" or "speed" or "recovery" or
        "library" or "ghost" or "tyres" or "radio" or "lights" or "fps-dip" or "fps-recovery" or "stall" or "sample" or
        "preparation" or "sector" or "lap" or "frame-time" or "benchmark-device" or "tv-benchmark" or "design" => true,
        "event" => entry.Message is "Paused" or "Resumed" ||
                   entry.Message.StartsWith("driver=", StringComparison.Ordinal) ||
                   entry.Message.StartsWith("Lap invalidated · ", StringComparison.Ordinal) ||
                   (entry.Message.StartsWith("Intro ", StringComparison.Ordinal) &&
                    entry.Message.Contains(" · cue ", StringComparison.Ordinal)),
        _ => false
    };

    // A barrier can drain the FIFO itself, even if a busy thread pool
    // hasn't started the scheduled job. Never wait for a task under _gate.
    private void Drain(bool background = false)
    {
        lock (_sink)
        {
            while (true)
            {
                (DateTime utc, LogEntry entry) next;
                lock (_pending)
                {
                    if (!_pending.TryDequeue(out next))
                    {
                        if (background) _scheduled = false;
                        return;
                    }
                }
                Persist(next.utc, next.entry, false);
            }
        }
    }

    internal string? FlushedPath()
    {
        lock (_gate)
        {
            Drain();
            return _failed ? null : FilePath;
        }
    }

    private bool Persist(DateTime utc, LogEntry entry, bool closing)
    {
        if (_file is null) return false;
        var (ms,kind,message) = entry;
        try
        {
            bool error = kind.ToLowerInvariant() is "error" or "exception" or "fatal" or "crash";
            bool routine = !closing && !error && !entry.IsMark;
            if (routine && _routineFull) return false;
            int limit = MaxBytes - (closing ? 0 : error ? ExitReserve : ErrorReserve);
            var line = JsonSerializer.SerializeToUtf8Bytes(new { utc, ms, kind, message });
            // Write the notice in FIFO order in both reports. Leave room for
            // manual bookmarks, then errors and a final clean shutdown.
            if (routine && _file.Position + line.Length + 1 > limit - MarkerReserve)
            {
                _routineFull = true;
                kind = "warning";
                message = "Run log size limit reached. Routine recording stopped. Space reserved for F8 marks, errors and exit.";
                entry = new(ms, kind, message);
                line = JsonSerializer.SerializeToUtf8Bytes(new { utc, ms, kind, message });
            }
            if (_file.Position + line.Length + 1 > limit) return false;
            _file.Write(line);
            _file.WriteByte((byte)'\n');
            // Flush every record to the OS in FIFO order. Force durable writes on errors and clean exit.
            _file.Flush(flushToDisk: error || closing);
            report?.Append(entry);
            return true;
        }
        catch (Exception ex) when (FileError(ex)) { _failed = true; Close(); return false; }
    }

    private static string Clean(string text, int limit)
    {
        text ??= "";
        if (Home.Length > 1)
        {
            text = text.Replace(Home, "~", StringComparison.OrdinalIgnoreCase);
            if (ForwardHome != Home)
                text = text.Replace(ForwardHome, "~", StringComparison.OrdinalIgnoreCase)
                    .Replace(EscapedHome, "~", StringComparison.OrdinalIgnoreCase);
        }
        text = text.ReplaceLineEndings(" ");
        return text.Length <= limit ? text : text[..(limit - 1)] + "…";
    }

    private static bool FileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private void Close()
    {
        try { _file?.Dispose(); }
        catch (Exception ex) when (FileError(ex)) { }
        _file = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            Append("exit", "Clean shutdown", closing: true);
            _disposed = true;
            Close();
        }
        report?.Dispose();
    }
}
