namespace C9CommsClock.Service;

public interface IPlayerIpcServer : IAsyncDisposable
{
    bool IsConnected { get; }

    event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

    event Action<bool>? ConnectionStateChanged;

    Task StartAsync(CancellationToken cancellationToken);

    Task PublishAsync(IpcEnvelope envelope, CancellationToken cancellationToken);
}

public interface ICrowdIpcClient : IAsyncDisposable
{
    bool IsConnected { get; }

    event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

    event Action<bool>? ConnectionStateChanged;

    Task StartAsync(CancellationToken cancellationToken);

    Task<bool> SendAsync(IpcEnvelope envelope, CancellationToken cancellationToken);
}