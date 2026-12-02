using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Logging;

namespace StadiaController.Services.Orchestration;

public sealed class ControllerManager : IControllerManager
{
    private static readonly TimeSpan DevicePollInterval = TimeSpan.FromMilliseconds(1500);

    private readonly IControllerDeviceDiscovery _discovery;
    private readonly IReadOnlyList<IControllerInputProvider> _providers;
    private readonly IInputSelectionService _selectionService;
    private readonly IMappingEngine _mappingEngine;
    private readonly IVirtualControllerManager _virtualControllerManager;
    private readonly IProfileManager _profileManager;
    private readonly ILogger<ControllerManager> _logger;
    private readonly LogRateLimiter _rateLimiter = new(TimeSpan.FromSeconds(5));
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Channel<MappedControllerOutput>? _outputChannel;
    private Channel<RumbleState>? _rumbleChannel;
    private CancellationTokenSource? _runCts;
    private Task? _discoveryLoopTask;
    private Task? _outputWorkerTask;
    private Task? _rumbleWorkerTask;

    private IControllerInputProvider? _activeProvider;
    private ControllerDeviceInfo? _activeDevice;
    private IReadOnlyList<ControllerDeviceInfo> _discoveredDevices = Array.Empty<ControllerDeviceInfo>();
    private ControllerState _currentInputState = ControllerState.Neutral;
    private MappedControllerOutput _currentOutputState = MappedControllerOutput.Neutral(VirtualControllerType.Xbox360);
    private bool _disposed;

    public ControllerManager(
        IControllerDeviceDiscovery discovery,
        IEnumerable<IControllerInputProvider> providers,
        IInputSelectionService selectionService,
        IMappingEngine mappingEngine,
        IVirtualControllerManager virtualControllerManager,
        IProfileManager profileManager,
        ILogger<ControllerManager> logger)
    {
        _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        _providers = providers?.ToList() ?? throw new ArgumentNullException(nameof(providers));
        _selectionService = selectionService ?? throw new ArgumentNullException(nameof(selectionService));
        _mappingEngine = mappingEngine ?? throw new ArgumentNullException(nameof(mappingEngine));
        _virtualControllerManager = virtualControllerManager ?? throw new ArgumentNullException(nameof(virtualControllerManager));
        _profileManager = profileManager ?? throw new ArgumentNullException(nameof(profileManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _virtualControllerManager.RumbleReceived += OnVirtualRumbleReceived;
        _profileManager.ActiveProfileChanged += OnActiveProfileChanged;
    }

    public bool IsRunning => _runCts is { IsCancellationRequested: false };
    public ControllerState CurrentInputState => _currentInputState;
    public MappedControllerOutput CurrentOutputState => _currentOutputState;
    public ControllerDeviceInfo? ActiveDevice => _activeDevice;
    public IReadOnlyList<ControllerDeviceInfo> DiscoveredDevices => _discoveredDevices;

    public event EventHandler<ControllerState>? InputStateUpdated;
    public event EventHandler<MappedControllerOutput>? OutputStateUpdated;
    public event EventHandler<IReadOnlyList<ControllerDeviceInfo>>? DiscoveredDevicesUpdated;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsRunning)
            {
                return;
            }

            _mappingEngine.SetProfile(_profileManager.ActiveProfile);
            _runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            _outputChannel = Channel.CreateBounded<MappedControllerOutput>(new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

            _rumbleChannel = Channel.CreateBounded<RumbleState>(new BoundedChannelOptions(1)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false
            });

            _outputWorkerTask = Task.Run(() => DrainOutputAsync(_outputChannel, _runCts.Token));
            _rumbleWorkerTask = Task.Run(() => DrainRumbleAsync(_rumbleChannel, _runCts.Token));
            _discoveryLoopTask = Task.Run(() => DiscoveryLoopAsync(_runCts.Token));

            _logger.LogInformation("ControllerManager started.");
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task RefreshDevicesAsync(CancellationToken cancellationToken = default)
    {
        var devices = await _discovery.DiscoverDevicesAsync(cancellationToken).ConfigureAwait(false);
        _discoveredDevices = devices;
        DiscoveredDevicesUpdated?.Invoke(this, devices);

        var selected = await _selectionService.EvaluateSelectionAsync(devices, cancellationToken).ConfigureAwait(false);
        await ReconcileActiveProviderAsync(selected, cancellationToken).ConfigureAwait(false);
    }

    private async Task DiscoveryLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await RefreshDevicesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (_rateLimiter.ShouldLog("discovery-poll-err"))
                {
                    _logger.LogWarning(ex, "Device discovery iteration failed.");
                }
            }

            try
            {
                await Task.Delay(DevicePollInterval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ReconcileActiveProviderAsync(
        ControllerDeviceInfo? targetDevice,
        CancellationToken cancellationToken)
    {
        var currentProvider = _activeProvider;
        var currentDevice = _activeDevice;

        var sameDevice = targetDevice is not null &&
                         currentDevice is not null &&
                         currentProvider is { IsRunning: true } &&
                         string.Equals(targetDevice.DevicePath, currentDevice.DevicePath, StringComparison.OrdinalIgnoreCase);

        if (sameDevice)
        {
            return;
        }

        if (currentProvider is not null)
        {
            await DetachCurrentProviderAsync().ConfigureAwait(false);
        }

        if (targetDevice is null)
        {
            await EmitNeutralStateAsync().ConfigureAwait(false);
            return;
        }

        var nextProvider = _providers.FirstOrDefault(p => p.SupportsDevice(targetDevice));
        if (nextProvider is null)
        {
            _logger.LogWarning(
                "No input provider registered for {Type} over {Transport}.",
                targetDevice.ControllerType,
                targetDevice.Transport);
            await EmitNeutralStateAsync().ConfigureAwait(false);
            return;
        }

        try
        {
            await _virtualControllerManager.EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);

            nextProvider.StateChanged += OnProviderStateChanged;
            nextProvider.Disconnected += OnProviderDisconnected;

            _activeProvider = nextProvider;
            _activeDevice = targetDevice;

            await nextProvider.StartAsync(targetDevice, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed starting provider for '{DeviceName}'.", targetDevice.ProductName);
            await DetachCurrentProviderAsync().ConfigureAwait(false);
            await EmitNeutralStateAsync().ConfigureAwait(false);
        }
    }

    private void OnProviderStateChanged(object? sender, ControllerState state)
    {
        _currentInputState = state;
        InputStateUpdated?.Invoke(this, state);

        var mapped = _mappingEngine.Process(state);
        _currentOutputState = mapped;
        OutputStateUpdated?.Invoke(this, mapped);

        _outputChannel?.Writer.TryWrite(mapped);

        if (mapped.TriggeredActions.Count > 0)
        {
            foreach (var action in mapped.TriggeredActions)
            {
                _ = ExecuteSpecialActionAsync(action);
            }
        }
    }

    private void OnProviderDisconnected(object? sender, string reason)
    {
        _logger.LogInformation("Active controller disconnected: {Reason}. Resetting to safe neutral state.", reason);
        _ = Task.Run(async () =>
        {
            await DetachCurrentProviderAsync().ConfigureAwait(false);
            await EmitNeutralStateAsync().ConfigureAwait(false);
        });
    }

    private void OnVirtualRumbleReceived(object? sender, RumbleState rumble)
    {
        _rumbleChannel?.Writer.TryWrite(rumble);
    }

    private void OnActiveProfileChanged(object? sender, ControllerProfile profile)
    {
        _mappingEngine.SetProfile(profile);
    }

    private async Task DrainOutputAsync(Channel<MappedControllerOutput> channel, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var output in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await _virtualControllerManager.PushOutputAsync(output, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private async Task DrainRumbleAsync(Channel<RumbleState> channel, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var rumble in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                var provider = _activeProvider;
                if (provider is { IsRunning: true })
                {
                    await provider.SetRumbleAsync(rumble, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private async Task ExecuteSpecialActionAsync(TriggeredSpecialAction action)
    {
        try
        {
            switch (action.ActionType)
            {
                case SpecialActionType.SwitchProfile when !string.IsNullOrWhiteSpace(action.Argument):
                    await _profileManager.SetActiveProfileAsync(action.Argument).ConfigureAwait(false);
                    break;

                case SpecialActionType.ToggleVirtualOutput:
                    var next = _virtualControllerManager.SelectedOutputType == VirtualControllerType.Xbox360
                        ? VirtualControllerType.DualShock4
                        : VirtualControllerType.Xbox360;
                    await _virtualControllerManager.SwitchOutputTypeAsync(next).ConfigureAwait(false);
                    break;

                case SpecialActionType.LaunchCommand when !string.IsNullOrWhiteSpace(action.Argument):
                    var shell = string.IsNullOrWhiteSpace(action.Shell) ? "pwsh" : action.Shell.Trim();
                    var argPrefix = shell.Contains("cmd", StringComparison.OrdinalIgnoreCase) ? "/C" : "-Command";
                    using (var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = shell,
                        Arguments = $"{argPrefix} \"{action.Argument.Replace("\"", "\\\"")}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }))
                    {
                        // Fire-and-forget non-blocking special action launch
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Special action {ActionType} failed.", action.ActionType);
        }
    }

    private async Task DetachCurrentProviderAsync()
    {
        var provider = _activeProvider;
        _activeProvider = null;
        _activeDevice = null;

        if (provider is not null)
        {
            provider.StateChanged -= OnProviderStateChanged;
            provider.Disconnected -= OnProviderDisconnected;
            try
            {
                await provider.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error stopping input provider.");
            }
        }
    }

    private async Task EmitNeutralStateAsync()
    {
        _mappingEngine.ResetEdgeState();
        _currentInputState = ControllerState.Neutral;
        var neutralOutput = MappedControllerOutput.Neutral(_virtualControllerManager.SelectedOutputType);
        _currentOutputState = neutralOutput;

        InputStateUpdated?.Invoke(this, ControllerState.Neutral);
        OutputStateUpdated?.Invoke(this, neutralOutput);
        await _virtualControllerManager.PushOutputAsync(neutralOutput).ConfigureAwait(false);
    }

    private async Task StopInternalAsync()
    {
        if (_runCts is not null)
        {
            await _runCts.CancelAsync().ConfigureAwait(false);
        }

        _outputChannel?.Writer.TryComplete();
        _rumbleChannel?.Writer.TryComplete();

        await DetachCurrentProviderAsync().ConfigureAwait(false);
        await EmitNeutralStateAsync().ConfigureAwait(false);
        await _virtualControllerManager.DisconnectAsync().ConfigureAwait(false);

        var tasks = new[] { _discoveryLoopTask, _outputWorkerTask, _rumbleWorkerTask }
            .Where(t => t is not null)
            .Cast<Task>()
            .ToArray();

        if (tasks.Length > 0)
        {
            try
            {
                await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Bounded teardown wait
            }
        }

        _discoveryLoopTask = null;
        _outputWorkerTask = null;
        _rumbleWorkerTask = null;
        _runCts?.Dispose();
        _runCts = null;

        _logger.LogInformation("ControllerManager stopped cleanly.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _virtualControllerManager.RumbleReceived -= OnVirtualRumbleReceived;
        _profileManager.ActiveProfileChanged -= OnActiveProfileChanged;

        await StopAsync().ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }
}
