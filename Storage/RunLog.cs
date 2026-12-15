using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrackLab;

/// <summary>One local, append-only playtest log per launch. Logging is best effort.</summary>
public sealed class RunLog : IDisposable
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private const int ErrorReserve = 64 * 1024, ExitReserve = 512;
    private static readonly Regex OwnName = new(
        @"\Atracklab-[0-9]{8}T[0-9]{6}\.[0-9]{7}Z-[0-9a-f]{32}\.jsonl\z");
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private readonly object _gate = new();
    private readonly Stopwatch _elapsed = Stopwatch.StartNew();
    private FileStream? _file;

    public string? FilePath { get; }

    public RunLog(string profile)
    {
        try
        {
            string directory = Path.Combine(profile, "runs");
            Directory.CreateDirectory(directory);
            string utc = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss.fffffff'Z'", CultureInfo.InvariantCulture);
            string path = Path.Combine(directory, $"tracklab-{utc}-{Guid.NewGuid():N}.jsonl");
            _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            FilePath = path;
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
        catch (Exception ex) when (FileError(ex)) { }
    }

    public void Write(string kind, string message)
    {
        lock (_gate) Append(kind, message);
    }

    private void Append(string kind, string message, bool closing = false)
    {
        if (_file is null) return;
        try
        {
            kind = Clean(kind, 48);
            bool error = kind.ToLowerInvariant() is "error" or "exception" or "fatal" or "crash";
            int limit = MaxBytes - (closing ? 0 : error ? ExitReserve : ErrorReserve);
            if (_file.Position >= limit) return;
            var line = JsonSerializer.SerializeToUtf8Bytes(new
            {
                utc = DateTime.UtcNow, ms = _elapsed.ElapsedMilliseconds, kind, message = Clean(message, 1024)
            });
            if (_file.Position + line.Length + 1 > limit) return;
            _file.Write(line);
            _file.WriteByte((byte)'\n');
            // Every event reaches the OS immediately. Force durable writes on errors and clean exit.
            _file.Flush(flushToDisk: error || closing);
        }
        catch (Exception ex) when (FileError(ex)) { Close(); }
    }

    private static string Clean(string text, int limit)
    {
        text ??= "";
        if (Home.Length > 1)
        {
            text = text.Replace(Home, "~", StringComparison.OrdinalIgnoreCase);
            if (Home.Contains('\\'))
                text = text.Replace(Home.Replace('\\', '/'), "~", StringComparison.OrdinalIgnoreCase)
                    .Replace(Home.Replace("\\", "\\\\"), "~", StringComparison.OrdinalIgnoreCase);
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
            Append("exit", "Clean shutdown", closing: true);
            Close();
        }
    }
}
