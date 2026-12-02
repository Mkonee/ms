using StadiaController.Core.Enums;
using StadiaController.Core.Models;

namespace StadiaController.Core.Interfaces;

public interface IMappingEngine
{
    ControllerProfile ActiveProfile { get; }

    void SetProfile(ControllerProfile profile);
    void ResetEdgeState();
    MappedControllerOutput Process(ControllerState inputState);
}

public interface IVirtualControllerBackend : IAsyncDisposable
{
    string BackendName { get; }
    bool IsLegacyTechnology { get; }
    VirtualControllerType? ActiveTargetType { get; }
    bool IsConnected { get; }

    event EventHandler<RumbleState>? RumbleReceived;

    Task<DriverStatus> GetStatusAsync(
        bool probeVirtualTargetCreation = false,
        CancellationToken cancellationToken = default);
    VirtualOutputCapabilities DescribeCapabilities(
        VirtualControllerType targetType,
        ControllerCapabilities sourceCapabilities);
    Task ConnectAsync(VirtualControllerType targetType, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    Task SubmitStateAsync(MappedControllerOutput state, CancellationToken cancellationToken = default);
}

public interface IVirtualControllerManager : IAsyncDisposable
{
    VirtualControllerType SelectedOutputType { get; }
    bool IsTargetConnected { get; }

    event EventHandler<RumbleState>? RumbleReceived;
    event EventHandler<VirtualControllerType>? OutputTypeChanged;

    VirtualOutputCapabilities GetCurrentCapabilities(ControllerCapabilities sourceCapabilities);
    Task SwitchOutputTypeAsync(VirtualControllerType targetType, CancellationToken cancellationToken = default);
    Task EnsureConnectedAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    Task PushOutputAsync(MappedControllerOutput state, CancellationToken cancellationToken = default);
}
