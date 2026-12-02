using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Output.Manager;

public sealed class VirtualControllerManager : IVirtualControllerManager
{
    private readonly IVirtualControllerBackend _backend;
    private readonly ILogger<VirtualControllerManager> _logger;
    private readonly SemaphoreSlim _switchLock = new(1, 1);

    private VirtualControllerType _selectedOutputType = VirtualControllerType.Xbox360;
    private volatile bool _isPausedForSwitch;
    private bool _disposed;

    public VirtualControllerManager(
        IVirtualControllerBackend backend,
        ILogger<VirtualControllerManager> logger)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _backend.RumbleReceived += OnBackendRumbleReceived;
    }

    public VirtualControllerType SelectedOutputType => _selectedOutputType;
    public bool IsTargetConnected => _backend.IsConnected;

    public event EventHandler<RumbleState>? RumbleReceived;
    public event EventHandler<VirtualControllerType>? OutputTypeChanged;

    public VirtualOutputCapabilities GetCurrentCapabilities(ControllerCapabilities sourceCapabilities) =>
        _backend.DescribeCapabilities(_selectedOutputType, sourceCapabilities);

    /// <summary>
    /// Enforces strict output switching sequence:
    /// 1. Stop forwarding
    /// 2. Release all virtual controls (submit Neutral)
    /// 3. Disconnect and dispose old virtual target
    /// 4. Create and verify new virtual target
    /// 5. Resume forwarding
    /// </summary>
    public async Task SwitchOutputTypeAsync(
        VirtualControllerType targetType,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _switchLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wasConnected = _backend.IsConnected;
            if (wasConnected && _backend.ActiveTargetType == targetType)
            {
                _selectedOutputType = targetType;
                return;
            }

            _logger.LogInformation("Switching virtual controller output to {TargetType}.", targetType);

            // Step 1: Stop forwarding
            _isPausedForSwitch = true;

            // Step 2: Release all controls on current target
            if (wasConnected && _backend.ActiveTargetType.HasValue)
            {
                await _backend.SubmitStateAsync(
                        MappedControllerOutput.Neutral(_backend.ActiveTargetType.Value),
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            // Step 3: Dispose old virtual target
            await _backend.DisconnectAsync(cancellationToken).ConfigureAwait(false);

            // Step 4: Create and verify new virtual target (if output was active)
            _selectedOutputType = targetType;
            if (wasConnected)
            {
                await _backend.ConnectAsync(targetType, cancellationToken).ConfigureAwait(false);
            }

            // Step 5: Resume forwarding
            _isPausedForSwitch = false;
            OutputTypeChanged?.Invoke(this, targetType);
        }
        catch
        {
            _isPausedForSwitch = false;
            throw;
        }
        finally
        {
            _switchLock.Release();
        }
    }

    public async Task EnsureConnectedAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _switchLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_backend.IsConnected || _backend.ActiveTargetType != _selectedOutputType)
            {
                await _backend.ConnectAsync(_selectedOutputType, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _switchLock.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _switchLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _isPausedForSwitch = true;
            if (_backend.IsConnected && _backend.ActiveTargetType.HasValue)
            {
                await _backend.SubmitStateAsync(
                        MappedControllerOutput.Neutral(_backend.ActiveTargetType.Value),
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            await _backend.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _isPausedForSwitch = false;
            _switchLock.Release();
        }
    }

    public Task PushOutputAsync(MappedControllerOutput state, CancellationToken cancellationToken = default)
    {
        if (_disposed || _isPausedForSwitch || !_backend.IsConnected)
        {
            return Task.CompletedTask;
        }

        return _backend.SubmitStateAsync(state, cancellationToken);
    }

    private void OnBackendRumbleReceived(object? sender, RumbleState e)
    {
        if (!_isPausedForSwitch)
        {
            RumbleReceived?.Invoke(this, e);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _backend.RumbleReceived -= OnBackendRumbleReceived;
        await DisconnectAsync().ConfigureAwait(false);
        await _backend.DisposeAsync().ConfigureAwait(false);
        _switchLock.Dispose();
    }
}
