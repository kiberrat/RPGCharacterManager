using Microsoft.Extensions.Logging;
using RPGCharacterManager.Core.Abstractions.Distribution;

namespace RPGCharacterManager.Infrastructure.Diagnostics;

/// <summary>Передаёт только класс, eventId и уровень ошибки; formatter и сообщения не читаются.</summary>
public sealed class DiagnosticsLoggerProvider(IDiagnosticsService diagnostics) : ILoggerProvider
{
    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new DiagnosticsLogger(diagnostics, categoryName);

    /// <inheritdoc />
    public void Dispose() { }

    private sealed class DiagnosticsLogger(IDiagnosticsService service, string category) : ILogger
    {
        public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Warning or LogLevel.Error or LogLevel.Critical;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) service.RecordError(category, eventId.Id, logLevel.ToString(), exception);
        }
    }
}
