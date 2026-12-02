using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Hid;
using StadiaController.Infrastructure.Logging;

namespace StadiaController.Input.Stadia;

public abstract class StadiaInputProviderBase : IControllerInputProvider
{
    private readonly StadiaReportParser _parser;
    private readonly StadiaStateNormalizer _normalizer;
    private readonly ILogger _logger;
    private readonly LogRateLimiter _rateLimiter = new(TimeSpan.FromSeconds(5));
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Win32HidDeviceHandle? _deviceHandle;
    private CancellationTokenSource? _readCts;
    private Task? _readLoopTask;
    private bool _disposed;

    protected StadiaInputProviderBase(
        StadiaReportParser parser,
        StadiaStateNormalizer normalizer,
        ILogger logger)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _normalizer = normalizer ?? throw new ArgumentNullException(nameof(normalizer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public ControllerType ControllerType => ControllerType.Stadia;
    public abstract ConnectionTransport SupportedTransport { get; }
    public ControllerDeviceInfo? ConnectedDevice { get; private set; }
    public bool IsRunning => _readLoopTask is { IsCompleted: false };

    public event EventHandler<ControllerState>? StateChanged;
    public event EventHandler<string>? Disconnected;

    public virtual bool SupportsDevice(ControllerDeviceInfo device) =>
        device.ControllerType == ControllerType.Stadia &&
        device.Transport == SupportedTransport;

    public async Task StartAsync(ControllerDeviceInfo device, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(device);

        if (!SupportsDevice(device))
        {
            throw new InvalidOperationException(
                $"Provider '{GetType().Name}' does not support {device.ControllerType} over {device.Transport}.");
        }

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopInternalAsync().ConfigureAwait(false);

            _deviceHandle = Win32HidDeviceHandle.Open(device.DevicePath);
            ConnectedDevice = device;

            _readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var bufferSize = Math.Max((int)device.InputReportByteLength, 64);

            _logger.LogInformation(
                "Started Stadia {Transport} provider on '{ProductName}' ({InstanceId}).",
                device.Transport,
                device.ProductName,
                device.InstanceId);

            _readLoopTask = Task.Run(() => ReadLoopAsync(_deviceHandle, device, bufferSize, _readCts.Token));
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

    public async Task SetRumbleAsync(RumbleState rumble, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rumble);

        var handle = _deviceHandle;
        var device = ConnectedDevice;
        if (handle is null || device is null)
        {
            return;
        }

        // Only transmit HID 0x05 rumble output when the device exposes a compatible output report descriptor
        if (SupportedTransport == ConnectionTransport.Bluetooth && device.OutputReportByteLength < 5)
        {
            if (_rateLimiter.ShouldLog("stadia-bt-rumble-unsupported"))
            {
                _logger.LogInformation(
                    "Stadia Bluetooth HID descriptor does not expose rumble output (OutputReportByteLength={Length}); skipping rumble.",
                    device.OutputReportByteLength);
            }
            return;
        }

        var packet = new byte[]
        {
            0x05,
            rumble.LargeMotor,
            rumble.LargeMotor,
            rumble.SmallMotor,
            rumble.SmallMotor
        };

        try
        {
            await handle.WriteOutputReportAsync(packet, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown/cancellation
        }
        catch (Exception ex)
        {
            if (_rateLimiter.ShouldLog("stadia-rumble-write"))
            {
                _logger.LogWarning(ex, "Failed writing rumble report to Stadia controller ({Transport}).", SupportedTransport);
            }
        }
    }

    private async Task ReadLoopAsync(
        Win32HidDeviceHandle handle,
        ControllerDeviceInfo device,
        int bufferSize,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferSize];
        var disconnectReason = "Stopped";

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var readBytes = await handle.ReadReportAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (readBytes <= 0)
                {
                    disconnectReason = "Device disconnected or closed";
                    break;
                }

                var span = buffer.AsSpan(0, readBytes);
                if (_parser.TryParse(device.Transport, span, DateTimeOffset.UtcNow, out var rawReport) &&
                    rawReport is not null)
                {
                    var normalized = _normalizer.Normalize(rawReport);
                    StateChanged?.Invoke(this, normalized);
                }
                else if (_rateLimiter.ShouldLog("stadia-unrecognized-report"))
                {
                    _logger.LogDebug(
                        "Ignored unrecognized Stadia HID report (length={Length}, reportId=0x{ReportId:X2}).",
                        readBytes,
                        readBytes > 0 ? buffer[0] : (byte)0);
                }
            }
        }
        catch (OperationCanceledException)
        {
            disconnectReason = "Cancelled";
        }
        catch (Exception ex)
        {
            disconnectReason = ex.Message;
            _logger.LogWarning(ex, "Stadia {Transport} read loop terminated unexpectedly.", device.Transport);
        }
        finally
        {
            StateChanged?.Invoke(this, ControllerState.Neutral);
            if (!cancellationToken.IsCancellationRequested)
            {
                Disconnected?.Invoke(this, disconnectReason);
            }
        }
    }

    private async Task StopInternalAsync()
    {
        if (_readCts is not null)
        {
            await _readCts.CancelAsync().ConfigureAwait(false);
        }

        if (_deviceHandle is not null)
        {
            await _deviceHandle.DisposeAsync().ConfigureAwait(false);
            _deviceHandle = null;
        }

        if (_readLoopTask is not null)
        {
            try
            {
                await _readLoopTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Bounded teardown wait
            }
            _readLoopTask = null;
        }

        _readCts?.Dispose();
        _readCts = null;
        ConnectedDevice = null;
        StateChanged?.Invoke(this, ControllerState.Neutral);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        await StopAsync().ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }
}

public sealed class StadiaUsbInputProvider(
    StadiaReportParser parser,
    StadiaStateNormalizer normalizer,
    ILogger<StadiaUsbInputProvider> logger)
    : StadiaInputProviderBase(parser, normalizer, logger)
{
    public override ConnectionTransport SupportedTransport => ConnectionTransport.Usb;
}

/// <summary>
/// Supports Google Stadia Controllers already flashed with Google's unlocked Bluetooth LE
/// HID firmware. Note: Google's official Stadia Bluetooth conversion tool ended Dec 31, 2024;
/// this provider does not perform firmware flashing.
/// </summary>
public sealed class StadiaBluetoothInputProvider(
    StadiaReportParser parser,
    StadiaStateNormalizer normalizer,
    ILogger<StadiaBluetoothInputProvider> logger)
    : StadiaInputProviderBase(parser, normalizer, logger)
{
    public override ConnectionTransport SupportedTransport => ConnectionTransport.Bluetooth;
}
