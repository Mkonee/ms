using System.Buffers.Binary;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Hid;
using StadiaController.Infrastructure.Logging;

namespace StadiaController.Input.DualShock4;

public abstract class DualShock4InputProviderBase : IControllerInputProvider
{
    private readonly IControllerReportParser _parser;
    private readonly DualShock4StateNormalizer _normalizer;
    private readonly ILogger _logger;
    private readonly LogRateLimiter _rateLimiter = new(TimeSpan.FromSeconds(5));
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private Win32HidDeviceHandle? _deviceHandle;
    private CancellationTokenSource? _readCts;
    private Task? _readLoopTask;
    private bool _disposed;

    protected DualShock4InputProviderBase(
        IControllerReportParser parser,
        DualShock4StateNormalizer normalizer,
        ILogger logger)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _normalizer = normalizer ?? throw new ArgumentNullException(nameof(normalizer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public ControllerType ControllerType => ControllerType.DualShock4;
    public abstract ConnectionTransport SupportedTransport { get; }
    public ControllerDeviceInfo? ConnectedDevice { get; private set; }
    public bool IsRunning => _readLoopTask is { IsCompleted: false };

    public event EventHandler<ControllerState>? StateChanged;
    public event EventHandler<string>? Disconnected;

    public bool SupportsDevice(ControllerDeviceInfo device) =>
        device.ControllerType == ControllerType.DualShock4 &&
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
            var bufferSize = Math.Max((int)device.InputReportByteLength, SupportedTransport == ConnectionTransport.Bluetooth ? 78 : 64);

            _logger.LogInformation(
                "Started DualShock 4 {Transport} provider on '{ProductName}' ({InstanceId}).",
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
        if (handle is null)
        {
            return;
        }

        var packet = BuildOutputPacket(rumble);
        try
        {
            await handle.WriteOutputReportAsync(packet, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Normal cancellation
        }
        catch (Exception ex)
        {
            if (_rateLimiter.ShouldLog("ds4-rumble-write"))
            {
                _logger.LogWarning(ex, "Failed writing DualShock 4 {Transport} output report.", SupportedTransport);
            }
        }
    }

    protected abstract byte[] BuildOutputPacket(RumbleState rumble);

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
                else if (_rateLimiter.ShouldLog("ds4-unrecognized-report"))
                {
                    _logger.LogDebug(
                        "Ignored unrecognized DS4 {Transport} HID report (length={Length}, reportId=0x{ReportId:X2}).",
                        device.Transport,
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
            _logger.LogWarning(ex, "DualShock 4 {Transport} read loop terminated unexpectedly.", device.Transport);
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

public sealed class DualShock4UsbInputProvider(
    DualShock4UsbReportParser parser,
    DualShock4StateNormalizer normalizer,
    ILogger<DualShock4UsbInputProvider> logger)
    : DualShock4InputProviderBase(parser, normalizer, logger)
{
    public override ConnectionTransport SupportedTransport => ConnectionTransport.Usb;

    protected override byte[] BuildOutputPacket(RumbleState rumble)
    {
        var packet = new byte[32];
        packet[0] = 0x05;
        packet[1] = 0xFF;
        packet[2] = 0x04;
        packet[4] = rumble.SmallMotor;
        packet[5] = rumble.LargeMotor;
        packet[6] = rumble.LightbarRed ?? 0x00;
        packet[7] = rumble.LightbarGreen ?? 0x18;
        packet[8] = rumble.LightbarBlue ?? 0x48;
        return packet;
    }
}

public sealed class DualShock4BluetoothInputProvider(
    DualShock4BluetoothReportParser parser,
    DualShock4StateNormalizer normalizer,
    ILogger<DualShock4BluetoothInputProvider> logger)
    : DualShock4InputProviderBase(parser, normalizer, logger)
{
    private static readonly uint[] Crc32Table = BuildCrc32Table();

    public override ConnectionTransport SupportedTransport => ConnectionTransport.Bluetooth;

    protected override byte[] BuildOutputPacket(RumbleState rumble)
    {
        var packet = new byte[78];
        packet[0] = 0x11;
        packet[1] = 0xC0;
        packet[2] = 0xA0;
        packet[3] = 0xFF;
        packet[4] = 0x04;
        packet[6] = rumble.SmallMotor;
        packet[7] = rumble.LargeMotor;
        packet[8] = rumble.LightbarRed ?? 0x00;
        packet[9] = rumble.LightbarGreen ?? 0x18;
        packet[10] = rumble.LightbarBlue ?? 0x48;

        // DualShock 4 Bluetooth output reports require CRC-32 seeded with 0xA2 header byte
        var crc = ComputeCrc32WithBtHeader(packet.AsSpan(0, 74));
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(74, 4), crc);
        return packet;
    }

    private static uint ComputeCrc32WithBtHeader(ReadOnlySpan<byte> payload)
    {
        var crc = 0xFFFFFFFFu;
        crc = Crc32Table[(crc ^ 0xA2) & 0xFF] ^ (crc >> 8);
        foreach (var b in payload)
        {
            crc = Crc32Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return ~crc;
    }

    private static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[i] = c;
        }
        return table;
    }
}
