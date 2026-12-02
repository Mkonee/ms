using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject
{
    private readonly IControllerManager _controllerManager;
    private readonly IVirtualControllerManager _virtualControllerManager;
    private readonly IInputSelectionService _selectionService;
    private readonly IDriverManager _driverManager;
    private readonly IProfileManager _profileManager;

    private long _reportCounter;

    public DashboardViewModel(
        IControllerManager controllerManager,
        IVirtualControllerManager virtualControllerManager,
        IInputSelectionService selectionService,
        IDriverManager driverManager,
        IProfileManager profileManager)
    {
        _controllerManager = controllerManager;
        _virtualControllerManager = virtualControllerManager;
        _selectionService = selectionService;
        _driverManager = driverManager;
        _profileManager = profileManager;

        AvailableOutputTypes = Enum.GetValues<VirtualControllerType>();
        SelectedOutputType = _virtualControllerManager.SelectedOutputType;
        ActiveProfileName = _profileManager.ActiveProfile.Name;
    }

    public IReadOnlyList<VirtualControllerType> AvailableOutputTypes { get; }
    public ObservableCollection<string> Warnings { get; } = new();

    [ObservableProperty] private bool _isBridgeRunning;
    [ObservableProperty] private bool _isPhysicalConnected;
    [ObservableProperty] private string _physicalDeviceName = "No physical controller detected";
    [ObservableProperty] private string _physicalTransportText = "—";
    [ObservableProperty] private bool _isVirtualOutputConnected;
    [ObservableProperty] private VirtualControllerType _selectedOutputType;
    [ObservableProperty] private string _driverSummary = "Checking ViGEmBus...";
    [ObservableProperty] private bool _isDriverAvailable;
    [ObservableProperty] private string _activeProfileName;
    [ObservableProperty] private string _inputActivitySummary = "Idle";
    [ObservableProperty] private string _statusBanner = string.Empty;

    public void RefreshSnapshot(long reportCounter)
    {
        _reportCounter = reportCounter;
        IsBridgeRunning = _controllerManager.IsRunning;

        var dev = _controllerManager.ActiveDevice;
        var input = _controllerManager.CurrentInputState;
        IsPhysicalConnected = dev is not null && input.IsConnected;
        PhysicalDeviceName = dev?.ProductName ?? "No physical controller detected";
        PhysicalTransportText = dev is null ? "—" : $"{dev.ControllerType} ({dev.Transport})";

        IsVirtualOutputConnected = _virtualControllerManager.IsTargetConnected;
        SelectedOutputType = _virtualControllerManager.SelectedOutputType;
        ActiveProfileName = _profileManager.ActiveProfile.Name;

        if (!IsPhysicalConnected)
        {
            InputActivitySummary = "Waiting for physical Stadia or DualShock 4 controller";
        }
        else
        {
            InputActivitySummary =
                $"Reports: {_reportCounter} | Buttons: {input.Buttons} | L({input.LeftStickX:F2}, {input.LeftStickY:F2}) | R({input.RightStickX:F2}, {input.RightStickY:F2})";
        }
    }

    [RelayCommand]
    private async Task RefreshStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            StatusBanner = string.Empty;
            var status = await _driverManager.CheckStatusAsync(probeVirtualTargetCreation: false, cancellationToken);
            IsDriverAvailable = status.State == DriverAvailabilityState.Available;
            DriverSummary = $"{status.State}: {status.Message}";

            Warnings.Clear();
            foreach (var warning in status.Warnings)
            {
                Warnings.Add(warning);
            }

            if (_selectionService.Mode == InputSelectionMode.Manual &&
                _controllerManager.ActiveDevice is null)
            {
                Warnings.Add("Manual input selection is active, and the selected device is currently disconnected.");
            }

            await _controllerManager.RefreshDevicesAsync(cancellationToken);
            RefreshSnapshot(_reportCounter);
        }
        catch (OperationCanceledException)
        {
            // Ignored on cancellation
        }
        catch (Exception ex)
        {
            StatusBanner = $"Refresh failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleBridgeAsync(CancellationToken cancellationToken)
    {
        try
        {
            StatusBanner = string.Empty;
            if (_controllerManager.IsRunning)
            {
                await _controllerManager.StopAsync(cancellationToken);
            }
            else
            {
                await _controllerManager.StartAsync(cancellationToken);
            }
            RefreshSnapshot(_reportCounter);
        }
        catch (Exception ex)
        {
            StatusBanner = $"Bridge toggle failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ToggleVirtualOutputAsync(CancellationToken cancellationToken)
    {
        try
        {
            StatusBanner = string.Empty;
            if (_virtualControllerManager.IsTargetConnected)
            {
                await _virtualControllerManager.DisconnectAsync(cancellationToken);
            }
            else
            {
                await _virtualControllerManager.EnsureConnectedAsync(cancellationToken);
            }
            RefreshSnapshot(_reportCounter);
        }
        catch (Exception ex)
        {
            StatusBanner = $"Virtual output error: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SwitchOutputTypeAsync(VirtualControllerType targetType, CancellationToken cancellationToken)
    {
        try
        {
            StatusBanner = string.Empty;
            await _virtualControllerManager.SwitchOutputTypeAsync(targetType, cancellationToken);
            RefreshSnapshot(_reportCounter);
        }
        catch (Exception ex)
        {
            StatusBanner = $"Failed switching virtual output to {targetType}: {ex.Message}";
        }
    }
}
