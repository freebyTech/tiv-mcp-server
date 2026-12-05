using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace tivMcp.Api.Tests.Fakes;

/// <summary>
/// Keeps everything the server writes to its log, at every level and with any exception, so a test
/// can check what did and did not reach the log.
/// </summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
  private readonly ConcurrentQueue<string> _entries = new();

  /// <summary>
  /// Each entry is the formatted message followed by the exception, if there was one.
  /// </summary>
  public IReadOnlyCollection<string> Entries => _entries;

  public ILogger CreateLogger(string categoryName) => new EntryLogger(_entries);

  public void Dispose() { }

  private sealed class EntryLogger(ConcurrentQueue<string> entries) : ILogger
  {
    public IDisposable? BeginScope<TState>(TState state)
      where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
      entries.Enqueue($"{formatter(state, exception)} {exception}");
    }
  }
}
