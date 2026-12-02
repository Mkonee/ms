using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Logging;
using StadiaController.Infrastructure.Native;
using StadiaController.Output.Translation;

namespace StadiaController.Output.Backends;

public sealed class ViGEmBackend : IVirtualControllerBackend
{
    public const string ViGEmDocsUrl = "https://github.com/nefarius/ViGEmBus";

    private readonly ILogger<ViGEmBackend> _logger;
    private readonly LogRateLimiter _rateLimiter = new(TimeSpan.FromSeconds(5));
    private readonly SemaphoreSlim _sync = new(1, 1);
    private readonly Channel<RumbleState> _rumbleChannel;
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly Task _rumbleWorker;

    private nint _clientHandle;
    private nint _targetHandle;
    private VirtualControllerType? _activeTargetType;
    private VigemX360NotificationCallback? _x360Callback;
    private VigemDs4NotificationCallback? _ds4Callback;
    private bool _disposed;

    public ViGEmBackend(ILogger<ViGEmBackend> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _rumbleChannel = Channel.CreateBounded<RumbleState>(new BoundedChannelOptions(4)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
        _rumbleWorker = Task.Run(() => DrainRumbleChannelAsync(_shutdownCts.Token));
    }

    public string BackendName => "ViGEmBus (ViGEmClient.dll)";
    public bool IsLegacyTechnology => true;
    public VirtualControllerType? ActiveTargetType => _activeTargetType;
    public bool IsConnected => _clientHandle != nint.Zero && _targetHandle != nint.Zero;

    public event EventHandler<RumbleState>? RumbleReceived;

    public Task<DriverStatus> GetStatusAsync(
        bool probeVirtualTargetCreation = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var warnings = new List<string>
            {
                "ViGEmBus is an archived/end-of-life virtual bus driver. It is treated as a replaceable initial backend behind IVirtualControllerBackend."
            };

            var serviceRunning = QueryViGEmServiceRunning(out var serviceInstalled);
            var clientVersion = ProbeViGEmClientFileVersion();

            if (!serviceInstalled)
            {
                return new DriverStatus(
                    BackendName,
                    DriverAvailabilityState.NotInstalled,
                    clientVersion,
                    ServiceRunning: false,
                    CanCreateVirtualTarget: false,
                    Message: "ViGEmBus kernel driver service ('vigembus') is not installed. Manual installation by the user is required.",
                    IsLegacyTechnology: true,
                    Warnings: warnings,
                    GuidanceUrl: ViGEmDocsUrl);
            }

            if (!serviceRunning)
            {
                warnings.Add("The 'vigembus' service exists but is not currently running.");
            }

            try
            {
                var client = ViGEmNative.vigem_alloc();
                if (client == nint.Zero)
                {
                    return new DriverStatus(
                        BackendName,
                        DriverAvailabilityState.Error,
                        clientVersion,
                        serviceRunning,
                        CanCreateVirtualTarget: false,
                        Message: "vigem_alloc() returned null.",
                        IsLegacyTechnology: true,
                        Warnings: warnings,
                        GuidanceUrl: ViGEmDocsUrl);
                }

                try
                {
                    var connectErr = ViGEmNative.vigem_connect(client);
                    if (connectErr != VigemError.None)
                    {
                        var state = connectErr switch
                        {
                            VigemError.BusNotFound => DriverAvailabilityState.NotInstalled,
                            VigemError.BusVersionMismatch => DriverAvailabilityState.VersionMismatch,
                            VigemError.BusAccessFailed => DriverAvailabilityState.AccessDenied,
                            _ => DriverAvailabilityState.Error
                        };

                        return new DriverStatus(
                            BackendName,
                            state,
                            clientVersion,
                            serviceRunning,
                            CanCreateVirtualTarget: false,
                            Message: $"ViGEm connection check returned {connectErr}.",
                            IsLegacyTechnology: true,
                            Warnings: warnings,
                            GuidanceUrl: ViGEmDocsUrl);
                    }

                    var canCreateTarget = true;
                    if (probeVirtualTargetCreation)
                    {
                        canCreateTarget = ProbeTargetCreation(client, warnings);
                    }

                    ViGEmNative.vigem_disconnect(client);

                    return new DriverStatus(
                        BackendName,
                        DriverAvailabilityState.Available,
                        clientVersion,
                        serviceRunning,
                        canCreateTarget,
                        canCreateTarget
                            ? "ViGEmBus and ViGEmClient.dll are available and ready."
                            : "ViGEmBus connected, but virtual target probe failed.",
                        IsLegacyTechnology: true,
                        Warnings: warnings,
                        GuidanceUrl: ViGEmDocsUrl);
                }
                finally
                {
                    ViGEmNative.vigem_free(client);
                }
            }
            catch (DllNotFoundException)
            {
                return new DriverStatus(
                    BackendName,
                    DriverAvailabilityState.NotInstalled,
                    clientVersion,
                    serviceRunning,
                    CanCreateVirtualTarget: false,
                    Message: "ViGEmClient.dll could not be found in the application directory or system PATH.",
                    IsLegacyTechnology: true,
                    Warnings: warnings,
                    GuidanceUrl: ViGEmDocsUrl);
            }
            catch (BadImageFormatException ex)
            {
                return new DriverStatus(
                    BackendName,
                    DriverAvailabilityState.Error,
                    clientVersion,
                    serviceRunning,
                    CanCreateVirtualTarget: false,
                    Message: $"ViGEmClient.dll architecture mismatch (expected x64): {ex.Message}",
                    IsLegacyTechnology: true,
                    Warnings: warnings,
                    GuidanceUrl: ViGEmDocsUrl);
            }
            catch (Exception ex)
            {
                return new DriverStatus(
                    BackendName,
                    DriverAvailabilityState.Error,
                    clientVersion,
                    serviceRunning,
                    CanCreateVirtualTarget: false,
                    Message: $"ViGEm status probe failed: {ex.Message}",
                    IsLegacyTechnology: true,
                    Warnings: warnings,
                    GuidanceUrl: ViGEmDocsUrl);
            }
        }, cancellationToken);
    }

    public VirtualOutputCapabilities DescribeCapabilities(
        VirtualControllerType targetType,
        ControllerCapabilities sourceCapabilities)
    {
        return targetType switch
        {
            VirtualControllerType.Xbox360 => new VirtualOutputCapabilities(
                VirtualControllerType.Xbox360,
                SupportsRumble: sourceCapabilities.HasRumble,
                SupportsLightbar: false,
                SupportsTouchpadInput: false,
                SupportsMotionInput: false,
                CapabilityNotes: sourceCapabilities.HasRumble
                    ? "Virtual Xbox 360 output supports buttons, sticks, analog triggers, and force-feedback rumble."
                    : "Virtual Xbox 360 output active; connected physical controller/transport does not expose rumble output."),

            VirtualControllerType.DualShock4 => new VirtualOutputCapabilities(
                VirtualControllerType.DualShock4,
                SupportsRumble: sourceCapabilities.HasRumble,
                SupportsLightbar: sourceCapabilities.HasLightbar,
                SupportsTouchpadInput: sourceCapabilities.HasTouchpad,
                SupportsMotionInput: sourceCapabilities.HasMotionSensors,
                CapabilityNotes: sourceCapabilities.HasTouchpad || sourceCapabilities.HasMotionSensors
                    ? "Virtual DualShock 4 output active with hardware touchpad/motion telemetry where supported by source."
                    : "Virtual DualShock 4 output active; physical source lacks touchpad/gyro hardware, so touchpad and motion fields remain neutral (not fabricated)."),

            _ => new VirtualOutputCapabilities(
                targetType,
                SupportsRumble: false,
                SupportsLightbar: false,
                SupportsTouchpadInput: false,
                SupportsMotionInput: false,
                CapabilityNotes: "Unsupported virtual target type.")
        };
    }

    public async Task ConnectAsync(VirtualControllerType targetType, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _sync.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsConnected && _activeTargetType == targetType)
            {
                return;
            }

            // Ensure any previous target is cleanly neutralized and disposed first
            DisconnectInternal();

            var client = ViGEmNative.vigem_alloc();
            if (client == nint.Zero)
            {
                throw new InvalidOperationException("vigem_alloc() failed to allocate ViGEm client.");
            }

            var connectErr = ViGEmNative.vigem_connect(client);
            if (connectErr != VigemError.None)
            {
                ViGEmNative.vigem_free(client);
                throw new InvalidOperationException($"vigem_connect() failed with {connectErr}.");
            }

            var target = targetType switch
            {
                VirtualControllerType.Xbox360 => ViGEmNative.vigem_target_x360_alloc(),
                VirtualControllerType.DualShock4 => ViGEmNative.vigem_target_ds4_alloc(),
                _ => throw new ArgumentOutOfRangeException(nameof(targetType), targetType, null)
            };

            if (target == nint.Zero)
            {
                ViGEmNative.vigem_disconnect(client);
                ViGEmNative.vigem_free(client);
                throw new InvalidOperationException($"Failed allocating virtual {targetType} target.");
            }

            var addErr = ViGEmNative.vigem_target_add(client, target);
            if (addErr != VigemError.None || !ViGEmNative.vigem_target_is_attached(target))
            {
                ViGEmNative.vigem_target_free(target);
                ViGEmNative.vigem_disconnect(client);
                ViGEmNative.vigem_free(client);
                throw new InvalidOperationException($"vigem_target_add({targetType}) failed with {addErr}.");
            }

            RegisterRumbleNotification(client, target, targetType);

            _clientHandle = client;
            _targetHandle = target;
            _activeTargetType = targetType;

            _logger.LogInformation("Connected virtual {TargetType} target via ViGEmBus.", targetType);
        }
        finally
        {
            _sync.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _sync.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            DisconnectInternal();
        }
        finally
        {
            _sync.Release();
        }
    }

    public async Task SubmitStateAsync(MappedControllerOutput state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        await _sync.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!IsConnected || _activeTargetType is null)
            {
                return;
            }

            var targetType = _activeTargetType.Value;
            VigemError err;

            if (targetType == VirtualControllerType.Xbox360)
            {
                var report = VirtualReportTranslator.ToXusbReport(state);
                err = ViGEmNative.vigem_target_x360_update(_clientHandle, _targetHandle, report);
            }
            else
            {
                var report = VirtualReportTranslator.ToDs4Report(state);
                err = ViGEmNative.vigem_target_ds4_update(_clientHandle, _targetHandle, report);
            }

            if (err != VigemError.None && _rateLimiter.ShouldLog("vigem-submit-err"))
            {
                _logger.LogWarning("ViGEm target update ({TargetType}) returned {Error}.", targetType, err);
            }
        }
        finally
        {
            _sync.Release();
        }
    }

    private void RegisterRumbleNotification(nint client, nint target, VirtualControllerType targetType)
    {
        if (targetType == VirtualControllerType.Xbox360)
        {
            _x360Callback = (_, _, largeMotor, smallMotor, _, _) =>
            {
                _ = _rumbleChannel.Writer.TryWrite(new RumbleState(largeMotor, smallMotor));
            };
            var err = ViGEmNative.vigem_target_x360_register_notification(client, target, _x360Callback, nint.Zero);
            if (err != VigemError.None)
            {
                _logger.LogWarning("Failed registering Xbox 360 rumble callback: {Error}.", err);
            }
        }
        else if (targetType == VirtualControllerType.DualShock4)
        {
            _ds4Callback = (_, _, largeMotor, smallMotor, lightbar, _) =>
            {
                _ = _rumbleChannel.Writer.TryWrite(
                    new RumbleState(largeMotor, smallMotor, lightbar.Red, lightbar.Green, lightbar.Blue));
            };
            var err = ViGEmNative.vigem_target_ds4_register_notification(client, target, _ds4Callback, nint.Zero);
            if (err != VigemError.None)
            {
                _logger.LogWarning("Failed registering DualShock 4 rumble callback: {Error}.", err);
            }
        }
    }

    private void DisconnectInternal()
    {
        if (_targetHandle == nint.Zero && _clientHandle == nint.Zero)
        {
            return;
        }

        var prevType = _activeTargetType;

        try
        {
            if (_clientHandle != nint.Zero && _targetHandle != nint.Zero && prevType.HasValue)
            {
                // Always neutralize all virtual inputs before unplugging
                if (prevType.Value == VirtualControllerType.Xbox360)
                {
                    _ = ViGEmNative.vigem_target_x360_update(
                        _clientHandle,
                        _targetHandle,
                        VirtualReportTranslator.ToXusbReport(MappedControllerOutput.Neutral(VirtualControllerType.Xbox360)));
                    ViGEmNative.vigem_target_x360_unregister_notification(_targetHandle);
                }
                else
                {
                    _ = ViGEmNative.vigem_target_ds4_update(
                        _clientHandle,
                        _targetHandle,
                        VirtualReportTranslator.ToDs4Report(MappedControllerOutput.Neutral(VirtualControllerType.DualShock4)));
                    ViGEmNative.vigem_target_ds4_unregister_notification(_targetHandle);
                }

                _ = ViGEmNative.vigem_target_remove(_clientHandle, _targetHandle);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error while releasing virtual {TargetType} target.", prevType);
        }
        finally
        {
            if (_targetHandle != nint.Zero)
            {
                ViGEmNative.vigem_target_free(_targetHandle);
                _targetHandle = nint.Zero;
            }

            if (_clientHandle != nint.Zero)
            {
                ViGEmNative.vigem_disconnect(_clientHandle);
                ViGEmNative.vigem_free(_clientHandle);
                _clientHandle = nint.Zero;
            }

            _x360Callback = null;
            _ds4Callback = null;
            _activeTargetType = null;

            if (prevType.HasValue)
            {
                _logger.LogInformation("Disconnected virtual {TargetType} target.", prevType.Value);
            }
        }
    }

    private async Task DrainRumbleChannelAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var rumble in _rumbleChannel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                RumbleReceived?.Invoke(this, rumble);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private static bool ProbeTargetCreation(nint client, List<string> warnings)
    {
        var probeTarget = ViGEmNative.vigem_target_x360_alloc();
        if (probeTarget == nint.Zero)
        {
            warnings.Add("vigem_target_x360_alloc() returned null during diagnostic probe.");
            return false;
        }

        try
        {
            var err = ViGEmNative.vigem_target_add(client, probeTarget);
            if (err != VigemError.None)
            {
                warnings.Add($"Diagnostic virtual target add returned {err}.");
                return false;
            }

            var attached = ViGEmNative.vigem_target_is_attached(probeTarget);
            _ = ViGEmNative.vigem_target_remove(client, probeTarget);
            return attached;
        }
        finally
        {
            ViGEmNative.vigem_target_free(probeTarget);
        }
    }

    private static bool QueryViGEmServiceRunning(out bool installed)
    {
        installed = false;
        var scm = ServiceNativeMethods.OpenSCManagerW(null, null, ServiceNativeMethods.SC_MANAGER_CONNECT);
        if (scm == nint.Zero)
        {
            return false;
        }

        try
        {
            var svc = ServiceNativeMethods.OpenServiceW(scm, "vigembus", ServiceNativeMethods.SERVICE_QUERY_STATUS);
            if (svc == nint.Zero)
            {
                return false;
            }

            installed = true;
            try
            {
                if (ServiceNativeMethods.QueryServiceStatusEx(
                        svc,
                        ServiceNativeMethods.SC_STATUS_PROCESS_INFO,
                        out var status,
                        (uint)Marshal.SizeOf<ServiceNativeMethods.SERVICE_STATUS_PROCESS>(),
                        out _))
                {
                    return status.dwCurrentState == ServiceNativeMethods.SERVICE_RUNNING;
                }
            }
            finally
            {
                _ = ServiceNativeMethods.CloseServiceHandle(svc);
            }
        }
        finally
        {
            _ = ServiceNativeMethods.CloseServiceHandle(scm);
        }

        return false;
    }

    private static string? ProbeViGEmClientFileVersion()
    {
        var localDll = Path.Combine(AppContext.BaseDirectory, "ViGEmClient.dll");
        if (!File.Exists(localDll))
        {
            return null;
        }

        var info = FileVersionInfo.GetVersionInfo(localDll);
        return info.FileVersion ?? info.ProductVersion;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        _rumbleChannel.Writer.TryComplete();
        await _shutdownCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await _rumbleWorker.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
        catch
        {
            // Ignore shutdown timeout
        }

        await DisconnectAsync().ConfigureAwait(false);
        _shutdownCts.Dispose();
        _sync.Dispose();
    }
}
