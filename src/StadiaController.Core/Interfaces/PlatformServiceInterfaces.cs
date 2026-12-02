using StadiaController.Core.Enums;
using StadiaController.Core.Models;

namespace StadiaController.Core.Interfaces;

public interface IProfileManager
{
    ControllerProfile ActiveProfile { get; }

    event EventHandler<ControllerProfile>? ActiveProfileChanged;

    Task<IReadOnlyList<ControllerProfile>> LoadAllAsync(CancellationToken cancellationToken = default);
    Task<ControllerProfile> SaveAsync(
        ControllerProfile profile,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default);
    Task DeleteAsync(string profileId, CancellationToken cancellationToken = default);
    Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task<ControllerProfile> ImportProfileAsync(
        string sourceFilePath,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default);
    Task ExportProfileAsync(
        string profileId,
        string destinationFilePath,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default);
}

public interface IApplicationSettingsService
{
    ApplicationSettings Current { get; }

    event EventHandler<ApplicationSettings>? SettingsChanged;

    Task<ApplicationSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default);
}

public interface IDriverManager
{
    Task<DriverStatus> CheckStatusAsync(
        bool probeVirtualTargetCreation = false,
        CancellationToken cancellationToken = default);
    Task<bool> OpenManualInstallGuidanceAsync(CancellationToken cancellationToken = default);
}

public interface IHidHideService
{
    Task<HidHideStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<bool> IsDeviceHiddenAsync(string deviceInstanceId, CancellationToken cancellationToken = default);
    Task HideDeviceAsync(
        string deviceInstanceId,
        bool userConfirmedConsent,
        CancellationToken cancellationToken = default);
    Task UnhideDeviceAsync(string deviceInstanceId, CancellationToken cancellationToken = default);
    Task UnhideAllAsync(CancellationToken cancellationToken = default);
}

public interface IDiagnosticsService
{
    Task<DiagnosticReport> GenerateReportAsync(CancellationToken cancellationToken = default);
    Task<string> ExportReportJsonAsync(string destinationPath, CancellationToken cancellationToken = default);
}
