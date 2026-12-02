using System.Collections.ObjectModel;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.App.Services;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public sealed partial class DiagnosticsViewModel : ObservableObject
{
    private readonly IDiagnosticsService _diagnosticsService;
    private readonly IUserInteractionService _ui;

    private long _reportCounter;

    public DiagnosticsViewModel(
        IDiagnosticsService diagnosticsService,
        IUserInteractionService ui)
    {
        _diagnosticsService = diagnosticsService;
        _ui = ui;
        AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
    }

    public ObservableCollection<ControllerDeviceInfo> DiscoveredDevices { get; } = new();
    public ObservableCollection<string> RecentLogs { get; } = new();

    [ObservableProperty] private string _appVersion;
    [ObservableProperty] private string _windowsVersion = "—";
    [ObservableProperty] private string _dotnetVersion = "—";
    [ObservableProperty] private string _architectureText = "—";
    [ObservableProperty] private string _backendStatusText = "—";
    [ObservableProperty] private string _activeOutputText = "None";
    [ObservableProperty] private string _reportActivityText = "0 reports processed";
    [ObservableProperty] private string _statusMessage = string.Empty;

    public void UpdateReportCount(long count)
    {
        _reportCounter = count;
        ReportActivityText = $"{_reportCounter} reports processed";
    }

    [RelayCommand]
    public async Task RefreshDiagnosticsAsync(CancellationToken cancellationToken)
    {
        try
        {
            StatusMessage = string.Empty;
            var report = await _diagnosticsService.GenerateReportAsync(cancellationToken);

            WindowsVersion = report.OsDescription;
            DotnetVersion = report.RuntimeVersion;
            ArchitectureText = report.ProcessArchitecture;
            BackendStatusText = $"{report.DriverStatus.BackendName} — {report.DriverStatus.State} ({report.DriverStatus.Message})";
            ActiveOutputText = report.ActiveVirtualOutput?.ToString() ?? "Disconnected";
            ReportActivityText = $"{_reportCounter} reports processed";

            DiscoveredDevices.Clear();
            foreach (var d in report.DiscoveredDevices)
            {
                DiscoveredDevices.Add(d);
            }

            RecentLogs.Clear();
            foreach (var line in report.RecentLogEntries.Reverse())
            {
                RecentLogs.Add(line);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Diagnostics refresh failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportDiagnosticsAsync(CancellationToken cancellationToken)
    {
        var path = _ui.ShowSaveJsonDialog("Export Diagnostic Report", $"stadia-diagnostics-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            await _diagnosticsService.ExportReportJsonAsync(path, cancellationToken);
            StatusMessage = $"Exported diagnostics JSON to {path}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export failed: {ex.Message}";
        }
    }
}
