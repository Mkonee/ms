using StadiaController.Core.Enums;
using StadiaController.Core.Models;

namespace StadiaController.Core.Interfaces;

public interface IControllerDeviceDiscovery
{
    Task<IReadOnlyList<ControllerDeviceInfo>> DiscoverDevicesAsync(CancellationToken cancellationToken = default);
}

public interface IControllerReportParser
{
    ControllerType SupportedType { get; }
    bool CanParse(ConnectionTransport transport, ReadOnlySpan<byte> payload);
    bool TryParse(
        ConnectionTransport transport,
        ReadOnlySpan<byte> payload,
        DateTimeOffset receivedUtc,
        out RawControllerReport? report);
}

public interface IControllerStateNormalizer
{
    ControllerType SupportedType { get; }
    ControllerState Normalize(RawControllerReport report);
}

public interface IControllerInputProvider : IAsyncDisposable
{
    ControllerType ControllerType { get; }
    ConnectionTransport SupportedTransport { get; }
    ControllerDeviceInfo? ConnectedDevice { get; }
    bool IsRunning { get; }

    event EventHandler<ControllerState>? StateChanged;
    event EventHandler<string>? Disconnected;

    bool SupportsDevice(ControllerDeviceInfo device);
    Task StartAsync(ControllerDeviceInfo device, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task SetRumbleAsync(RumbleState rumble, CancellationToken cancellationToken = default);
}

public interface IInputSelectionService
{
    InputSelectionMode Mode { get; }
    string? SelectedDeviceId { get; }
    ControllerDeviceInfo? ActiveDevice { get; }

    event EventHandler<ControllerDeviceInfo?>? ActiveDeviceChanged;

    Task SetModeAsync(InputSelectionMode mode, CancellationToken cancellationToken = default);
    Task SelectDeviceAsync(string? deviceId, CancellationToken cancellationToken = default);
    Task<ControllerDeviceInfo?> EvaluateSelectionAsync(
        IReadOnlyList<ControllerDeviceInfo> availableDevices,
        CancellationToken cancellationToken = default);
}

public interface IControllerManager : IAsyncDisposable
{
    bool IsRunning { get; }
    ControllerState CurrentInputState { get; }
    MappedControllerOutput CurrentOutputState { get; }
    ControllerDeviceInfo? ActiveDevice { get; }
    IReadOnlyList<ControllerDeviceInfo> DiscoveredDevices { get; }

    event EventHandler<ControllerState>? InputStateUpdated;
    event EventHandler<MappedControllerOutput>? OutputStateUpdated;
    event EventHandler<IReadOnlyList<ControllerDeviceInfo>>? DiscoveredDevicesUpdated;

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task RefreshDevicesAsync(CancellationToken cancellationToken = default);
}
