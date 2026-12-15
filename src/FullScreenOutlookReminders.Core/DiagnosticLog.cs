using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace FullScreenOutlookReminders.Core;

public enum DiagnosticLaunchMode
{
    Normal,
    Background,
    ApplyUpdate,
    Demo,
    SettingsPreview,
    Supervisor,
}

public enum DiagnosticExitReason
{
    Unknown,
    UserRequested,
    SingleInstance,
    UpdateRestart,
    UpdateApplySucceeded,
    UpdateApplyFailed,
    SessionEnding,
    StartupFailed,
    UnexpectedFailure,
    PreviewCompleted,
    SupervisorComplete,
}

public enum DiagnosticExceptionSource
{
    Startup,
    Dispatcher,
    AppDomain,
    UnobservedTask,
    SettingsPersistence,
}

public sealed class DiagnosticLog
{
    private const long DefaultMaximumFileBytes = 128 * 1024;
    private const int DefaultMaximumEntryCharacters = 4 * 1024;
    private readonly object sync = new();
    private readonly string path;
    private readonly string previousPath;
    private readonly long maximumFileBytes;
    private readonly int maximumEntryCharacters;

    public DiagnosticLog(
        string path,
        long maximumFileBytes = DefaultMaximumFileBytes,
        int maximumEntryCharacters = DefaultMaximumEntryCharacters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (maximumFileBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumFileBytes));
        if (maximumEntryCharacters <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumEntryCharacters));
        this.path = path;
        previousPath = path + ".previous";
        this.maximumFileBytes = maximumFileBytes;
        this.maximumEntryCharacters = maximumEntryCharacters;
    }

    public bool WriteStartup(
        string version,
        int processId,
        int sessionId,
        DiagnosticLaunchMode mode) =>
        Write(
            $"event=startup version={Token(version)} pid={processId} session={sessionId} mode={mode}");

    public bool WriteExit(DiagnosticExitReason reason, int exitCode) =>
        Write($"event=exit reason={reason} code={exitCode}");

    public bool WriteSessionEnding(string reason) =>
        Write($"event=session-ending reason={Token(reason)}");

    public bool WriteException(
        DiagnosticExceptionSource source,
        Exception exception)
    {
        var summary = new StringBuilder(
            $"event=exception source={source} {ExceptionSummary(exception)}");
        var methods = SafeMethodTrail(exception);
        if (methods.Count > 0)
            summary.Append(" methods=").AppendJoin('>', methods);
        return Write(summary.ToString());
    }

    public bool WriteSupervisor(string summary)
    {
        var builder = new StringBuilder(summary.Length);
        foreach (var character in summary)
        {
            builder.Append(
                char.IsLetterOrDigit(character) ||
                character is ' ' or '=' or '.' or '_' or '-'
                    ? character
                    : '_');
        }
        return Write($"event=supervisor {builder}");
    }

    private bool Write(string message)
    {
        var line = $"{DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)} {message}";
        if (line.Length > maximumEntryCharacters)
            line = line[..maximumEntryCharacters];
        line += Environment.NewLine;
        var bytes = Encoding.UTF8.GetBytes(line);
        try
        {
            lock (sync)
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                if (File.Exists(path) &&
                    new FileInfo(path).Length + bytes.LongLength > maximumFileBytes)
                {
                    File.Move(path, previousPath, overwrite: true);
                }
                using var stream = new FileStream(
                    path,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite);
                stream.Write(bytes);
            }
            return true;
        }
        catch (IOException ex)
        {
            Trace.TraceError($"Diagnostic log write failed: {ex.GetType().Name}");
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            Trace.TraceError($"Diagnostic log write failed: {ex.GetType().Name}");
            return false;
        }
    }

    private static string ExceptionSummary(Exception exception)
    {
        var types = new List<string>();
        var current = exception;
        var depth = 0;
        while (current is not null && depth < 4)
        {
            types.Add($"{Token(current.GetType().FullName)}:{current.HResult}");
            current = current.InnerException;
            depth++;
        }
        return "types=" + string.Join('>', types);
    }

    private static IReadOnlyList<string> SafeMethodTrail(Exception exception)
    {
        var methods = new List<string>();
        try
        {
            foreach (var frame in new StackTrace(exception, false).GetFrames() ?? [])
            {
                var method = frame.GetMethod();
                if (method?.DeclaringType is null) continue;
                methods.Add(
                    $"{Token(method.DeclaringType.FullName)}.{Token(method.Name)}");
                if (methods.Count == 6) break;
            }
        }
        catch (Exception ex) when (
            ex is ArgumentException or InvalidOperationException)
        {
        }
        return methods;
    }

    private static string Token(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "unknown";
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(
                char.IsLetterOrDigit(character) || character is '.' or '_' or '-'
                    ? character
                    : '_');
        }
        return builder.ToString();
    }
}
