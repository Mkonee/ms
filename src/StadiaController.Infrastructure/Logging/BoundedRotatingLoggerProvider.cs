using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using StadiaController.Infrastructure.Storage;

namespace StadiaController.Infrastructure.Logging;

public interface IBoundedLogReader
{
    IReadOnlyList<string> GetRecentEntries(int maxCount = 200);
    string LogDirectory { get; }
}

public sealed class BoundedRotatingLoggerProvider : ILoggerProvider, IBoundedLogReader
{
    private const int MaxInMemoryEntries = 500;
    private const long MaxFileSizeBytes = 2 * 1024 * 1024; // 2 MiB
    private const int MaxArchivedFiles = 5;

    private readonly ConcurrentQueue<string> _ringBuffer = new();
    private readonly Channel<string> _writeQueue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _writerTask;
    private readonly string _currentLogPath;
    private int _entryCount;

    public BoundedRotatingLoggerProvider(string? logDirectory = null)
    {
        LogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "logs")
            : logDirectory;

        Directory.CreateDirectory(LogDirectory);
        _currentLogPath = Path.Combine(LogDirectory, "stadia-advanced.log");

        _writeQueue = Channel.CreateBounded<string>(new BoundedChannelOptions(1024)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _writerTask = Task.Run(() => ProcessLogQueueAsync(_cts.Token));
    }

    public string LogDirectory { get; }

    public ILogger CreateLogger(string categoryName) => new BoundedLogger(this, categoryName);

    public IReadOnlyList<string> GetRecentEntries(int maxCount = 200)
    {
        var snapshot = _ringBuffer.ToArray();
        if (snapshot.Length <= maxCount)
        {
            return snapshot;
        }

        return snapshot[^maxCount..];
    }

    internal void EnqueueLine(string line)
    {
        _ringBuffer.Enqueue(line);
        var count = Interlocked.Increment(ref _entryCount);
        while (count > MaxInMemoryEntries && _ringBuffer.TryDequeue(out _))
        {
            count = Interlocked.Decrement(ref _entryCount);
        }

        _ = _writeQueue.Writer.TryWrite(line);
    }

    private async Task ProcessLogQueueAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var line in _writeQueue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    RotateIfNeeded();
                    await File.AppendAllTextAsync(_currentLogPath, line + Environment.NewLine, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Never crash application due to log sink I/O errors
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_currentLogPath))
        {
            return;
        }

        var info = new FileInfo(_currentLogPath);
        if (info.Length < MaxFileSizeBytes)
        {
            return;
        }

        for (var i = MaxArchivedFiles - 1; i >= 1; i--)
        {
            var src = Path.Combine(LogDirectory, $"stadia-advanced.{i}.log");
            var dst = Path.Combine(LogDirectory, $"stadia-advanced.{i + 1}.log");
            if (File.Exists(src))
            {
                File.Move(src, dst, overwrite: true);
            }
        }

        var firstArchive = Path.Combine(LogDirectory, "stadia-advanced.1.log");
        File.Move(_currentLogPath, firstArchive, overwrite: true);
    }

    public void Dispose()
    {
        _writeQueue.Writer.TryComplete();
        _cts.Cancel();
        try
        {
            _writerTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Ignore shutdown wait errors
        }
        _cts.Dispose();
    }

    private sealed class BoundedLogger(BoundedRotatingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            var timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            var formatted = exception is null
                ? $"{timestamp} [{logLevel}] {category}: {message}"
                : $"{timestamp} [{logLevel}] {category}: {message} | {exception.GetType().Name}: {exception.Message}";

            owner.EnqueueLine(formatted);
        }
    }
}

public sealed class LogRateLimiter
{
    private readonly ConcurrentDictionary<string, long> _lastLogTicks = new();
    private readonly long _intervalTicks;

    public LogRateLimiter(TimeSpan minimumInterval)
    {
        _intervalTicks = minimumInterval.Ticks;
    }

    public bool ShouldLog(string key)
    {
        var now = Environment.TickCount64 * TimeSpan.TicksPerMillisecond;
        while (true)
        {
            if (!_lastLogTicks.TryGetValue(key, out var previous))
            {
                if (_lastLogTicks.TryAdd(key, now))
                {
                    return true;
                }
                continue;
            }

            if (now - previous < _intervalTicks)
            {
                return false;
            }

            if (_lastLogTicks.TryUpdate(key, now, previous))
            {
                return true;
            }
        }
    }
}
