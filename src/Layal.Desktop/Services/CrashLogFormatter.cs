namespace Layal.Services;

internal static class CrashLogFormatter
{
    public static string Format(DateTimeOffset timestamp, string source, Exception? exception)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var safeSource = DiagnosticsService.Redact(source);
        var exceptionType = exception?.GetType().FullName ?? "Unknown";
        var stack = DiagnosticsService.Redact(exception?.StackTrace);
        var result = $"[{timestamp:O}] {safeSource}: {exceptionType}{Environment.NewLine}{stack}{Environment.NewLine}{Environment.NewLine}";
        return result;
    }
}
