using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Adapter;

public sealed class NamedPipeCrowdClient : ICrowdIpcClient
{
    public const string ConnectionLostCode = "C9-IPC-001";

    private readonly object _lifecycleSync = new();
    private readonly object _connectionSync = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly string _pipeName;
    private readonly ILogger<NamedPipeCrowdClient> _logger;
    private CancellationTokenSource? _lifetime;
    private Task? _clientTask;
    private NamedPipeClientStream? _connectionPipe;
    private StreamWriter? _writer;
    private bool _isConnected;
    private bool _absenceLogged;

    public NamedPipeCrowdClient(string pipeName, ILogger<NamedPipeCrowdClient> logger)
    {
        _pipeName = pipeName;
        _logger = logger;
    }

    public bool IsConnected
    {
        get
        {
            lock (_connectionSync)
            {
                return _isConnected;
            }
        }
    }

    public event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

    public event Action<bool>? ConnectionStateChanged;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_lifecycleSync)
        {
            if (_clientTask is not null)
            {
                throw new InvalidOperationException("The crowd IPC client has already been started.");
            }

            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _clientTask = RunAsync(_lifetime.Token);
        }

        return Task.CompletedTask;
    }

    public async Task<bool> SendAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.ProtocolVersion != IpcEnvelope.CurrentProtocolVersion
            || envelope.Votes is null
            || envelope.Votes.Count != 1
            || string.IsNullOrWhiteSpace(envelope.Votes[0])
            || string.IsNullOrWhiteSpace(envelope.SessionId)
            || envelope.State is not null
            || envelope.Tally is not null)
        {
            return false;
        }

        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            StreamWriter? writer;
            lock (_connectionSync)
            {
                writer = _isConnected ? _writer : null;
            }

            if (writer is null)
            {
                return false;
            }

            await writer.WriteLineAsync(IpcEnvelope.Serialize(envelope).AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            _logger.LogDebug(exception, "The player pipe connection ended while sending a vote.");
            SetConnected(false);
            return false;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? lifetime;
        Task? clientTask;
        NamedPipeClientStream? pipe;
        lock (_lifecycleSync)
        {
            lifetime = _lifetime;
            clientTask = _clientTask;
            _lifetime = null;
        }

        lifetime?.Cancel();
        lock (_connectionSync)
        {
            pipe = _connectionPipe;
        }

        pipe?.Dispose();
        if (clientTask is not null)
        {
            try
            {
                await clientTask;
            }
            catch (OperationCanceledException) when (lifetime?.IsCancellationRequested == true)
            {
            }
        }

        lifetime?.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var retryDelay = CrowdReconnectPolicy.InitialDelay;
        LogUnavailableOnce();
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeClientStream? pipe = null;
            StreamWriter? writer = null;
            var connectedThisAttempt = false;
            try
            {
                pipe = new NamedPipeClientStream(
                    ".",
                    _pipeName,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync((int)retryDelay.TotalMilliseconds, cancellationToken);

                writer = new StreamWriter(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
                {
                    AutoFlush = true
                };
                connectedThisAttempt = true;
                lock (_connectionSync)
                {
                    _connectionPipe = pipe;
                    _writer = writer;
                }

                SetConnected(true);
                retryDelay = CrowdReconnectPolicy.InitialDelay;
                using var reader = new StreamReader(
                    pipe,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024,
                    leaveOpen: true);
                await ReadPlayerAsync(reader, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException or TimeoutException)
            {
                _logger.LogDebug(exception, "The player pipe connection ended.");
            }
            catch (ArgumentException exception)
            {
                _logger.LogError("{event} {Code} {Message}", ConnectionLostCode, ConnectionLostCode, "The configured pipe endpoint is invalid.");
                _logger.LogDebug(exception, "The named pipe endpoint could not be opened.");
                break;
            }
            finally
            {
                SetConnected(false, reportLoss: !cancellationToken.IsCancellationRequested);
                lock (_connectionSync)
                {
                    if (ReferenceEquals(_connectionPipe, pipe))
                    {
                        _connectionPipe = null;
                        _writer = null;
                    }
                }

                try
                {
                    writer?.Dispose();
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    _logger.LogDebug(exception, "The crowd pipe writer was already closed.");
                }

                if (pipe is not null)
                {
                    await pipe.DisposeAsync();
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!connectedThisAttempt)
            {
                retryDelay = CrowdReconnectPolicy.NextDelay(retryDelay);
            }
        }
    }

    private async Task ReadPlayerAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                return;
            }

            IpcEnvelope? envelope;
            try
            {
                envelope = IpcEnvelope.Deserialize(line);
            }
            catch (JsonException)
            {
                return;
            }

            if (envelope is null || !envelope.IsValidPlayerMessage())
            {
                continue;
            }

            await NotifyEnvelopeReceivedAsync(envelope, cancellationToken);
        }
    }

    private async Task NotifyEnvelopeReceivedAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        var handlers = EnvelopeReceived;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Func<IpcEnvelope, CancellationToken, Task>>())
        {
            await handler(envelope, cancellationToken);
        }
    }

    private void LogUnavailableOnce()
    {
        lock (_connectionSync)
        {
            if (_absenceLogged)
            {
                return;
            }

            _absenceLogged = true;
        }

        _logger.LogWarning("{event} {Code} {state}", ConnectionLostCode, ConnectionLostCode, "player_absent");
    }

    private void SetConnected(bool connected, bool reportLoss = true)
    {
        bool changed;
        lock (_connectionSync)
        {
            changed = _isConnected != connected;
            _isConnected = connected;
            _absenceLogged = !connected;
        }

        if (!changed)
        {
            return;
        }

        if (connected)
        {
            _logger.LogInformation("{event} {state}", "PLAYER_CONNECTED", "connected");
        }
        else
        {
            if (reportLoss)
            {
                _logger.LogWarning("{event} {Code} {state}", ConnectionLostCode, ConnectionLostCode, "disconnected");
            }
            else
            {
                _logger.LogInformation("{event} {state}", "PLAYER_DISCONNECTED", "shutdown");
            }
        }

        NotifyConnectionChanged(connected);
    }

    private void NotifyConnectionChanged(bool connected)
    {
        var handlers = ConnectionStateChanged;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Action<bool>>())
        {
            try
            {
                handler(connected);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "{event} {Code}", ConnectionLostCode, ConnectionLostCode);
            }
        }
    }
}

public static class CrowdReconnectPolicy
{
    public static TimeSpan InitialDelay { get; } = TimeSpan.FromMilliseconds(250);

    public static TimeSpan MaximumDelay { get; } = TimeSpan.FromSeconds(5);

    public static TimeSpan NextDelay(TimeSpan current)
    {
        if (current <= TimeSpan.Zero)
        {
            return InitialDelay;
        }

        return current.Ticks >= MaximumDelay.Ticks / 2
            ? MaximumDelay
            : TimeSpan.FromTicks(current.Ticks * 2);
    }
}