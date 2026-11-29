using Microsoft.Extensions.Logging;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;

/// <summary>
///  Records every log entry: the formatted message and each structured argument.
/// </summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<LogEntry> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
            ? pairs.Select(p => p.Value?.ToString() ?? string.Empty).ToList()
            : new List<string>();

        Entries.Add(new LogEntry(logLevel, formatter(state, exception), values));
    }

    /// <summary>
    ///  Everything that was logged, as one string (messages and structured values).
    /// </summary>
    public string AllText => string.Join(Environment.NewLine, Entries.Select(e => e.Message + " " + string.Join(" ", e.Values)));
}

public sealed record LogEntry(LogLevel Level, string Message, List<string> Values);
