using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace TrackLab;

// Only entries that reached the bounded JSONL log are queued. Disk writes and
// formatting happen off the game thread. The raw log remains authoritative.
internal sealed class ReadableRunLog : IDisposable
{
    readonly Channel<LogEntry> queue = Channel.CreateUnbounded<LogEntry>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    readonly Task writer;
    internal string FilePath { get; }
    volatile bool failed;
    internal bool Available => !failed;
    static readonly Regex OwnFile = new(@"\Atracklab-[0-9]{8}T[0-9]{6}\.[0-9]{7}Z-[0-9a-f]{32}\.txt\z");

    static bool ProtectedLocation(string directory)
    {
        if (!OperatingSystem.IsWindows()) return false;
        // Even an elevated launch must not put personal reports in the
        // shared installation tree.
        foreach (var location in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root=Environment.GetFolderPath(location);
            if (root.Length>0 && Path.GetFullPath(directory).StartsWith(
                Path.TrimEndingDirectorySeparator(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    static string? Report(string profile, string preferred, string raw, bool create, out FileStream? stream)
    {
        stream=null;
        foreach (var directory in new[] { preferred, Path.Combine(profile, "Logs", "Sessions") })
        {
            try
            {
                if (ProtectedLocation(directory)) continue;
                var folder = new DirectoryInfo(directory);
                if (folder.Parent is {Exists:true} parent && (parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                if (create) folder.Create();
                if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                string path = Path.Combine(directory, Path.GetFileNameWithoutExtension(raw) + ".txt");
                if (create)
                    stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                else if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    continue;
                return path;
            }
            catch (Exception ex) when (FileError(ex)) { }
        }
        return null;
    }

    internal static string? Find(string profile, string preferred, string raw) =>
        Report(profile,preferred,raw,false,out _);

    internal static ReadableRunLog? Open(string profile, string preferred, string raw)
    {
        Report(profile,preferred,raw,true,out var stream);
        return stream==null?null:new ReadableRunLog(stream);
    }

    static bool FileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    ReadableRunLog(FileStream stream)
    {
        FilePath = stream.Name;
        writer = Task.Run(() => WriteReport(stream));
    }

    void TrimOldReports()
    {
        try
        {
            foreach (var file in new DirectoryInfo(Path.GetDirectoryName(FilePath)!).EnumerateFiles("tracklab-*.txt")
                .Where(f => f.FullName!=FilePath && OwnFile.IsMatch(f.Name)).OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(19))
            {
                try
                {
                    if (file.FullName == FilePath || (file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    using (file.Open(FileMode.Open, FileAccess.Read, FileShare.None)) { }
                    file.Delete();
                }
                catch (Exception ex) when (FileError(ex)) { }
            }
        }
        catch (Exception ex) when (FileError(ex)) { }
    }

    async Task WriteReport(Stream stream)
    {
        try
        {
            using var output = new StreamWriter(stream, new UTF8Encoding(true));
            output.WriteLine($"TrackLab   |   {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}   |   Elapsed time in minutes and seconds");
            output.WriteLine("Private session log. Use the F9 report preview for sharing.");
            output.WriteLine("Without final totals, this run may still be open or recording was interrupted.");
            output.WriteLine();
            output.Flush();
            TrimOldReports();
            int errors = 0, warnings = 0, stalls = 0, laps = 0, designs = 0, designRejects = 0;
            await foreach (var e in queue.Reader.ReadAllAsync())
            {
                switch (e.Kind)
                {
                    case "error" or "exception" or "fatal" or "crash": errors++; break;
                    case "warning": warnings++; break;
                    case "stall": stalls++; break;
                    case "lap": laps++; break;
                    case "design":
                        designs++;
                        if (e.Message.Contains("rejected", StringComparison.OrdinalIgnoreCase)) designRejects++;
                        break;
                    case "tyres": continue;
                    case "session": output.WriteLine(); break;
                }
                string message = e.Message;
                int detail = e.Kind switch
                {
                    "sample" => message.IndexOf(" · ", StringComparison.Ordinal),
                    "session" => message.IndexOf(" · layout=", StringComparison.Ordinal),
                    "radio" => message.LastIndexOf(" · ", StringComparison.Ordinal),
                    "impact" => message.IndexOf(" · normalMps=", StringComparison.Ordinal),
                    _ => message.IndexOf(" gear=", StringComparison.Ordinal)
                };
                if (detail > 0) message = message[..detail];
                output.WriteLine($"{e.Ms / 60000,3}:{e.Ms / 1000 % 60:00}.{e.Ms % 1000:000}   {e.Kind,-14} {message}");
                if (e.Kind == "exit")
                    output.WriteLine($"\nLap events {laps}   |   Editor edits {designs} (rejected {designRejects})   |   Errors {errors}   |   Warnings {warnings}   |   Stalls {stalls}");
                output.Flush();
            }
        }
        catch (Exception ex) when (FileError(ex)) { failed=true; queue.Writer.TryComplete(); }
    }

    internal void Append(LogEntry entry) => queue.Writer.TryWrite(entry);
    public void Dispose()
    {
        queue.Writer.TryComplete();
        writer.Wait(TimeSpan.FromSeconds(2));
    }
}
