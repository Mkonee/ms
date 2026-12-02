using System.Runtime.InteropServices;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Logging;
using StadiaController.Infrastructure.Storage;

namespace StadiaController.Services.Diagnostics;

public sealed class DiagnosticsService(
    IDriverManager driverManager,
    IHidHideService hidHideService,
    IControllerDeviceDiscovery discovery,
    IControllerManager controllerManager,
    IVirtualControllerManager virtualControllerManager,
    IBoundedLogReader logReader) : IDiagnosticsService
{
    public async Task<DiagnosticReport> GenerateReportAsync(CancellationToken cancellationToken = default)
    {
        var driverStatusTask = driverManager.CheckStatusAsync(probeVirtualTargetCreation: false, cancellationToken);
        var hidHideTask = hidHideService.GetStatusAsync(cancellationToken);
        var devicesTask = discovery.DiscoverDevicesAsync(cancellationToken);

        await Task.WhenAll(driverStatusTask, hidHideTask, devicesTask).ConfigureAwait(false);

        return new DiagnosticReport(
            GeneratedUtc: DateTimeOffset.UtcNow,
            OsDescription: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeVersion: RuntimeInformation.FrameworkDescription,
            DriverStatus: await driverStatusTask.ConfigureAwait(false),
            HidHideStatus: await hidHideTask.ConfigureAwait(false),
            DiscoveredDevices: await devicesTask.ConfigureAwait(false),
            ActiveInputDevice: controllerManager.ActiveDevice,
            ActiveVirtualOutput: virtualControllerManager.IsTargetConnected
                ? virtualControllerManager.SelectedOutputType
                : null,
            RecentLogEntries: logReader.GetRecentEntries(100));
    }

    public async Task<string> ExportReportJsonAsync(
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var report = await GenerateReportAsync(cancellationToken).ConfigureAwait(false);
        await AtomicJsonFileStore.WriteAtomicAsync(destinationPath, report, cancellationToken)
            .ConfigureAwait(false);
        return destinationPath;
    }
}
