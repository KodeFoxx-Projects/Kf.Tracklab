using Godot;
using System;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TrackLab;

/// <summary>Register and dispose on the Godot main thread. Reports can arrive on any thread.</summary>
public sealed partial class EngineDiagnostics : IDisposable
{
    private readonly ErrorListener listener;
    private readonly object gate = new();
    private Action<string, string>? write;
    [ThreadStatic] private static bool reporting;

    public EngineDiagnostics(Action<string, string> write)
    {
        this.write = write ?? throw new ArgumentNullException(nameof(write));
        listener = new ErrorListener { Owner = this };
        OS.AddLogger(listener);
        AppDomain.CurrentDomain.UnhandledException += Unhandled;
        TaskScheduler.UnobservedTaskException += Unobserved;
    }

    // Only structured engine diagnostics belong here. Normal prints and stderr stay on the console.
    private sealed partial class ErrorListener : Logger
    {
        internal EngineDiagnostics? Owner;

        public override void _LogError(string function, string file, int line, string code, string rationale,
            bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            var type = (ErrorType)errorType;
            Owner?.Report(type == ErrorType.Warning ? "warning" : "error", () =>
            {
                var text = new StringBuilder($"Godot {type} ");
                text.Append(Clean(string.IsNullOrWhiteSpace(rationale) ? code : rationale));
                Frame(text, function, file, line);
                int remaining = 6;
                foreach (var trace in scriptBacktraces)
                {
                    int count = Math.Min(remaining, trace.GetFrameCount());
                    for (int i = 0; i < count; ++i)
                        Frame(text, trace.GetFrameFunction(i), trace.GetFrameFile(i), trace.GetFrameLine(i));
                    remaining -= count;
                    if (remaining == 0) break;
                }
                return text.ToString();
            });
        }
    }

    private void Unhandled(object sender, UnhandledExceptionEventArgs args)
    {
        if (args.ExceptionObject is Exception error) ReportException(error);
    }

    // Leave exception observation and termination policy to the runtime.
    private void Unobserved(object? sender, UnobservedTaskExceptionEventArgs args) =>
        ReportException(args.Exception);

    internal void ReportException(Exception error) => Report("error", () =>
    {
        var cause = error.GetBaseException();
        var text = new StringBuilder($"Managed {cause.GetType().FullName} ");
        text.Append(Clean(cause.Message));
        var trace = new StackTrace(cause, true);
        for (int i = 0; i < Math.Min(6, trace.FrameCount); ++i)
        {
            var frame = trace.GetFrame(i)!;
            var method = frame.GetMethod();
            Frame(text, $"{method?.DeclaringType?.FullName}.{method?.Name}", frame.GetFileName(), frame.GetFileLineNumber());
        }
        return text.ToString();
    });

    private static void Frame(StringBuilder text, string function, string? file, int line)
    {
        file = file?[(file.LastIndexOfAny(['/', '\\']) + 1)..];
        if (string.IsNullOrEmpty(function) && string.IsNullOrEmpty(file)) return;
        text.Append(" at ").Append(Clean(function));
        if (!string.IsNullOrEmpty(file)) text.Append(" (").Append(Clean(file)).Append(':').Append(line).Append(')');
    }

    // Never log absolute paths, embedded newlines or variable values from stack frames.
    private static readonly Regex LocalPath = new(
        """(?:[a-zA-Z]:[\\/]|\\\\|(?:^|[\s"'(])/)[^"'\r\n]*""", RegexOptions.NonBacktracking);

    private static string Clean(string text)
    {
        string value = LocalPath.Replace(text, " [path]");
        var chars = value[..Math.Min(value.Length, 768)].ToCharArray();
        for (int i = 0; i < chars.Length; ++i)
            if (char.IsControl(chars[i])) chars[i] = ' ';
        return new string(chars);
    }

    private void Report(string kind, Func<string> format)
    {
        if (reporting) return;
        reporting = true;
        try
        {
            string message = format();
            lock (gate) write?.Invoke(kind, message);
        }
        catch (Exception) { /* Diagnostics must never throw back into the engine or the finalizer. */ }
        finally { reporting = false; }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (write == null) return;
            write = null;
        }
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        TaskScheduler.UnobservedTaskException -= Unobserved;
        OS.RemoveLogger(listener);
        listener.Owner = null;
        listener.Dispose();
    }
}
