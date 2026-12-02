using StadiaController.Core.Enums;

namespace StadiaController.Core.Models;

public sealed record DriverStatus(
    string BackendName,
    DriverAvailabilityState State,
    string? Version,
    bool ServiceRunning,
    bool CanCreateVirtualTarget,
    string Message,
    bool IsLegacyTechnology,
    IReadOnlyList<string> Warnings,
    string? GuidanceUrl = null);

public sealed record HidHideStatus(
    HidHideAvailabilityState State,
    string? CliPath,
    bool IsCloakingActive,
    IReadOnlyList<string> HiddenDeviceInstanceIds,
    string Message,
    IReadOnlyList<string> Warnings);

public sealed record ApplicationSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public InputSelectionMode InputSelectionMode { get; init; } = InputSelectionMode.AutoDetect;
    public string? PreferredDeviceId { get; init; }
    public VirtualControllerType PreferredOutputType { get; init; } = VirtualControllerType.Xbox360;
    public string ActiveProfileId { get; init; } = "default";
    public string DefaultProfileId { get; init; } = "default";
    public bool MinimizeToTrayOnClose { get; init; }
    public bool LaunchOnWindowsStartup { get; init; }
    public bool AutoStartBridgeOnLaunch { get; init; } = true;
    public bool EnableVibration { get; init; } = true;
    public int DevicePollIntervalMs { get; init; } = 1500;
    public string MinimumLogLevel { get; init; } = "Information";
    public string? ProfileStoragePath { get; init; }
    public bool HidHideConsentAcknowledged { get; init; }
}

public sealed record DiagnosticReport(
    DateTimeOffset GeneratedUtc,
    string OsDescription,
    string ProcessArchitecture,
    string RuntimeVersion,
    DriverStatus DriverStatus,
    HidHideStatus HidHideStatus,
    IReadOnlyList<ControllerDeviceInfo> DiscoveredDevices,
    ControllerDeviceInfo? ActiveInputDevice,
    VirtualControllerType? ActiveVirtualOutput,
    IReadOnlyList<string> RecentLogEntries);
