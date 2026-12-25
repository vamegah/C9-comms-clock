using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Adapter;

public sealed class NamedPipePlayerServer : IPlayerIpcServer
{
    public const string ConnectionLostCode = "C9-IPC-001";

    private readonly object _lifecycleSync = new();
    private readonly object _connectionSync = new();
    private readonly object _stateSync = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly string _pipeName;
    private readonly ILogger<NamedPipePlayerServer> _logger;
    private CancellationTokenSource? _lifetime;
    private Task? _serverTask;
    private NamedPipeServerStream? _connectionPipe;
    private StreamWriter? _writer;
    private IpcEnvelope? _latestState;
    private IpcEnvelope? _latestTally;
    private bool _isConnected;
    private bool _absenceLogged;
    private bool _everConnected;

    public NamedPipePlayerServer(string pipeName, ILogger<NamedPipePlayerServer> logger)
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
            if (_serverTask is not null)
            {
                throw new InvalidOperationException("The player IPC server has already been started.");
            }

            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _serverTask = RunAsync(_lifetime.Token);
        }

        return Task.CompletedTask;
    }

    public async Task PublishAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        lock (_stateSync)
        {
            if (envelope.State is not null)
            {
                _latestState = envelope;
            }

            if (envelope.Tally is not null)
            {
                _latestTally = envelope;
            }
        }

        await WriteEnvelopeAsync(envelope, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? lifetime;
        Task? serverTask;
        NamedPipeServerStream? pipe;
        lock (_lifecycleSync)
        {
            lifetime = _lifetime;
            serverTask = _serverTask;
            _lifetime = null;
        }

        lifetime?.Cancel();
        lock (_connectionSync)
        {
            pipe = _connectionPipe;
        }

        if (pipe?.IsConnected == true)
        {
            try
            {
                pipe.Disconnect();
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
            {
                _logger.LogDebug(exception, "The player pipe was already disconnected.");
            }
        }

        pipe?.Dispose();
        if (serverTask is not null)
        {
            try
            {
                await serverTask;
            }
            catch (OperationCanceledException) when (lifetime?.IsCancellationRequested == true)
            {
            }
        }

        lifetime?.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            StreamWriter? writer = null;
            try
            {
                LogUnavailableOnce();
                pipe = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken);

                writer = new StreamWriter(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
                {
                    AutoFlush = true
                };
                lock (_connectionSync)
                {
                    _connectionPipe = pipe;
                    _writer = writer;
                }

                SetConnected(true);
                await SendLatestAsync(cancellationToken);
                using var reader = new StreamReader(
                    pipe,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024,
                    leaveOpen: true);
                await ReadClientAsync(reader, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ArgumentException exception)
            {
                _logger.LogError("{event} {Code} {Message}", ConnectionLostCode, ConnectionLostCode, "The configured pipe endpoint is invalid.");
                _logger.LogDebug(exception, "The named pipe endpoint could not be created.");
                break;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                if (pipe is null)
                {
                    _logger.LogError("{event} {Code} {state}", ConnectionLostCode, ConnectionLostCode, "pipe_unavailable");
                    _logger.LogDebug(exception, "The player pipe endpoint could not be created.");
                    break;
                }

                _logger.LogDebug(exception, "The crowd pipe connection ended.");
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
                    _logger.LogDebug(exception, "The player pipe writer was already closed.");
                }

                if (pipe is not null)
                {
                    await pipe.DisposeAsync();
                }
            }
        }
    }

    private async Task ReadClientAsync(StreamReader reader, CancellationToken cancellationToken)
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

            if (envelope is null || !envelope.IsValidCrowdVote())
            {
                continue;
            }

            await NotifyEnvelopeReceivedAsync(envelope, cancellationToken);
        }
    }

    private async Task SendLatestAsync(CancellationToken cancellationToken)
    {
        IpcEnvelope? state;
        IpcEnvelope? tally;
        lock (_stateSync)
        {
            state = _latestState;
            tally = _latestTally;
        }

        if (state is not null)
        {
            await WriteEnvelopeAsync(state, cancellationToken);
        }

        if (tally is not null)
        {
            await WriteEnvelopeAsync(tally, cancellationToken);
        }
    }

    private async Task WriteEnvelopeAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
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
                return;
            }

            var serialized = IpcEnvelope.Serialize(envelope);
            await writer.WriteLineAsync(serialized.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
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

        _logger.LogWarning("{event} {Code} {state}", ConnectionLostCode, ConnectionLostCode, "crowd_absent");
    }

    private void SetConnected(bool connected, bool reportLoss = true)
    {
        bool changed;
        lock (_connectionSync)
        {
            changed = _isConnected != connected;
            _isConnected = connected;
            if (connected)
            {
                _everConnected = true;
                _absenceLogged = false;
            }
            else if (_everConnected && changed)
            {
                _absenceLogged = true;
            }
        }

        if (!changed)
        {
            return;
        }

        if (connected)
        {
            _logger.LogInformation("{event} {state}", "CROWD_CONNECTED", "connected");
        }
        else
        {
            if (reportLoss)
            {
                _logger.LogWarning("{event} {Code} {state}", ConnectionLostCode, ConnectionLostCode, "disconnected");
            }
            else
            {
                _logger.LogInformation("{event} {state}", "CROWD_DISCONNECTED", "shutdown");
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