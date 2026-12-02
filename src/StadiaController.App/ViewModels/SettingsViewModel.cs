using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.App.Services;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Storage;

namespace StadiaController.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IApplicationSettingsService _settingsService;
    private readonly IInputSelectionService _selectionService;
    private readonly IVirtualControllerManager _virtualControllerManager;
    private readonly IControllerManager _controllerManager;
    private readonly IUserInteractionService _ui;

    public SettingsViewModel(
        IApplicationSettingsService settingsService,
        IInputSelectionService selectionService,
        IVirtualControllerManager virtualControllerManager,
        IControllerManager controllerManager,
        IUserInteractionService ui)
    {
        _settingsService = settingsService;
        _selectionService = selectionService;
        _virtualControllerManager = virtualControllerManager;
        _controllerManager = controllerManager;
        _ui = ui;

        SelectionModes = Enum.GetValues<InputSelectionMode>();
        OutputTypes = Enum.GetValues<VirtualControllerType>();
        LogLevels = ["Information", "Warning", "Error", "Debug"];

        LoadFromSettings(_settingsService.Current);
    }

    public IReadOnlyList<InputSelectionMode> SelectionModes { get; }
    public IReadOnlyList<VirtualControllerType> OutputTypes { get; }
    public IReadOnlyList<string> LogLevels { get; }
    public ObservableCollection<ControllerDeviceInfo> DiscoveredDevices { get; } = new();

    [ObservableProperty] private bool _autoStartBridgeOnLaunch;
    [ObservableProperty] private bool _launchOnWindowsStartup;
    [ObservableProperty] private bool _minimizeToTrayOnClose;
    [ObservableProperty] private InputSelectionMode _inputSelectionMode;
    [ObservableProperty] private string? _preferredDeviceId;
    [ObservableProperty] private VirtualControllerType _preferredOutputType;
    [ObservableProperty] private int _devicePollIntervalMs;
    [ObservableProperty] private bool _enableVibration;
    [ObservableProperty] private string _minimumLogLevel = "Information";
    [ObservableProperty] private string _profileStoragePath = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public void LoadFromSettings(ApplicationSettings settings)
    {
        AutoStartBridgeOnLaunch = settings.AutoStartBridgeOnLaunch;
        LaunchOnWindowsStartup = settings.LaunchOnWindowsStartup;
        MinimizeToTrayOnClose = settings.MinimizeToTrayOnClose;
        InputSelectionMode = settings.InputSelectionMode;
        PreferredDeviceId = settings.PreferredDeviceId;
        PreferredOutputType = settings.PreferredOutputType;
        DevicePollIntervalMs = settings.DevicePollIntervalMs;
        EnableVibration = settings.EnableVibration;
        MinimumLogLevel = settings.MinimumLogLevel;
        ProfileStoragePath = string.IsNullOrWhiteSpace(settings.ProfileStoragePath)
            ? Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "profiles")
            : settings.ProfileStoragePath;

        DiscoveredDevices.Clear();
        foreach (var d in _controllerManager.DiscoveredDevices)
        {
            DiscoveredDevices.Add(d);
        }
    }

    [RelayCommand]
    private void BrowseProfileDirectory()
    {
        var folder = _ui.ShowBrowseFolderDialog("Select Profile Storage Folder", ProfileStoragePath);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            ProfileStoragePath = folder;
        }
    }

    [RelayCommand]
    private async Task SaveSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var clampedPoll = Math.Clamp(DevicePollIntervalMs, 500, 10000);
            DevicePollIntervalMs = clampedPoll;

            var updated = _settingsService.Current with
            {
                AutoStartBridgeOnLaunch = AutoStartBridgeOnLaunch,
                LaunchOnWindowsStartup = LaunchOnWindowsStartup,
                MinimizeToTrayOnClose = MinimizeToTrayOnClose,
                InputSelectionMode = InputSelectionMode,
                PreferredDeviceId = PreferredDeviceId,
                PreferredOutputType = PreferredOutputType,
                DevicePollIntervalMs = clampedPoll,
                EnableVibration = EnableVibration,
                MinimumLogLevel = MinimumLogLevel,
                ProfileStoragePath = ProfileStoragePath.Trim()
            };

            await _settingsService.SaveAsync(updated, cancellationToken);
            await _selectionService.SetModeAsync(InputSelectionMode, cancellationToken);
            await _selectionService.SelectDeviceAsync(PreferredDeviceId, cancellationToken);
            await _virtualControllerManager.SwitchOutputTypeAsync(PreferredOutputType, cancellationToken);
            await _controllerManager.RefreshDevicesAsync(cancellationToken);

            StatusMessage = "Settings saved and applied.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed saving settings: {ex.Message}";
        }
    }
}
