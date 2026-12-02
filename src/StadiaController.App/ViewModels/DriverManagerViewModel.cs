using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.App.Services;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public sealed partial class DriverManagerViewModel : ObservableObject
{
    private readonly IDriverManager _driverManager;
    private readonly IHidHideService _hidHideService;
    private readonly IControllerManager _controllerManager;
    private readonly IUserInteractionService _ui;

    public DriverManagerViewModel(
        IDriverManager driverManager,
        IHidHideService hidHideService,
        IControllerManager controllerManager,
        IUserInteractionService ui)
    {
        _driverManager = driverManager;
        _hidHideService = hidHideService;
        _controllerManager = controllerManager;
        _ui = ui;
    }

    public ObservableCollection<string> DriverWarnings { get; } = new();
    public ObservableCollection<string> HidHideWarnings { get; } = new();
    public ObservableCollection<string> HiddenDeviceIds { get; } = new();
    public ObservableCollection<ControllerDeviceInfo> PhysicalDevices { get; } = new();

    [ObservableProperty] private string _driverStateText = "Unknown";
    [ObservableProperty] private string _driverVersionText = "—";
    [ObservableProperty] private string _serviceStatusText = "—";
    [ObservableProperty] private string _targetCreationText = "Not probed";
    [ObservableProperty] private string _driverMessage = string.Empty;

    [ObservableProperty] private string _hidHideStateText = "Unknown";
    [ObservableProperty] private string _hidHideMessage = string.Empty;
    [ObservableProperty] private bool _userConfirmedHidHideConsent;
    [ObservableProperty] private ControllerDeviceInfo? _selectedPhysicalDevice;
    [ObservableProperty] private string _actionStatusMessage = string.Empty;

    [RelayCommand]
    public async Task RefreshAllAsync(CancellationToken cancellationToken)
    {
        await ProbeDriverInternalAsync(probeTargetCreation: false, cancellationToken);
    }

    [RelayCommand]
    private async Task ProbeVirtualTargetAsync(CancellationToken cancellationToken)
    {
        await ProbeDriverInternalAsync(probeTargetCreation: true, cancellationToken);
    }

    private async Task ProbeDriverInternalAsync(bool probeTargetCreation, CancellationToken cancellationToken)
    {
        try
        {
            ActionStatusMessage = string.Empty;
            var driver = await _driverManager.CheckStatusAsync(probeTargetCreation, cancellationToken);
            DriverStateText = driver.State.ToString();
            DriverVersionText = driver.Version ?? "Unavailable";
            ServiceStatusText = driver.ServiceRunning ? "Running (vigembus)" : "Not running / Not installed";
            TargetCreationText = probeTargetCreation
                ? (driver.CanCreateVirtualTarget ? "Verified (Virtual X360 target probe passed)" : "Failed")
                : (driver.CanCreateVirtualTarget ? "Ready" : "Unavailable");
            DriverMessage = driver.Message;

            DriverWarnings.Clear();
            foreach (var w in driver.Warnings)
            {
                DriverWarnings.Add(w);
            }

            var hh = await _hidHideService.GetStatusAsync(cancellationToken);
            HidHideStateText = hh.State.ToString();
            HidHideMessage = hh.Message;

            HidHideWarnings.Clear();
            foreach (var w in hh.Warnings)
            {
                HidHideWarnings.Add(w);
            }

            HiddenDeviceIds.Clear();
            foreach (var id in hh.HiddenDeviceInstanceIds)
            {
                HiddenDeviceIds.Add(id);
            }

            PhysicalDevices.Clear();
            foreach (var dev in _controllerManager.DiscoveredDevices.Where(d => !d.IsVirtualDevice))
            {
                PhysicalDevices.Add(dev);
            }
            SelectedPhysicalDevice ??= PhysicalDevices.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ActionStatusMessage = $"Driver/HidHide check failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task OpenDriverGuidanceAsync(CancellationToken cancellationToken)
    {
        var opened = await _driverManager.OpenManualInstallGuidanceAsync(cancellationToken);
        ActionStatusMessage = opened
            ? "Opened official ViGEmBus manual guidance in your browser."
            : "Could not open driver guidance URL.";
    }

    [RelayCommand]
    private async Task HideSelectedDeviceAsync(CancellationToken cancellationToken)
    {
        if (SelectedPhysicalDevice is null)
        {
            ActionStatusMessage = "Select a physical controller first.";
            return;
        }

        if (!UserConfirmedHidHideConsent)
        {
            ActionStatusMessage = "Check the explicit consent box before hiding a physical controller.";
            return;
        }

        if (!_ui.Confirm(
                "Confirm HidHide Cloaking",
                $"Hide '{SelectedPhysicalDevice.ProductName}' ({SelectedPhysicalDevice.InstanceId}) from other applications? Only whitelisted apps will see it until unhidden."))
        {
            return;
        }

        try
        {
            await _hidHideService.HideDeviceAsync(
                SelectedPhysicalDevice.InstanceId,
                userConfirmedConsent: true,
                cancellationToken);
            ActionStatusMessage = $"HidHide hid '{SelectedPhysicalDevice.ProductName}'.";
            await ProbeDriverInternalAsync(false, cancellationToken);
        }
        catch (Exception ex)
        {
            ActionStatusMessage = $"HidHide hide failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task UnhideSelectedDeviceAsync(CancellationToken cancellationToken)
    {
        if (SelectedPhysicalDevice is null) return;
        try
        {
            await _hidHideService.UnhideDeviceAsync(SelectedPhysicalDevice.InstanceId, cancellationToken);
            ActionStatusMessage = $"Unhid '{SelectedPhysicalDevice.ProductName}'.";
            await ProbeDriverInternalAsync(false, cancellationToken);
        }
        catch (Exception ex)
        {
            ActionStatusMessage = $"Unhide failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task UnhideAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _hidHideService.UnhideAllAsync(cancellationToken);
            ActionStatusMessage = "Unhid all HidHide-cloaked devices and turned cloaking off.";
            await ProbeDriverInternalAsync(false, cancellationToken);
        }
        catch (Exception ex)
        {
            ActionStatusMessage = $"Unhide all failed: {ex.Message}";
        }
    }
}
