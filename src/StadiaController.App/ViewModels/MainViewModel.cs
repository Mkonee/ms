using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public enum AppPage
{
    Dashboard = 0,
    ControllerTester = 1,
    Mapping = 2,
    Profiles = 3,
    Settings = 4,
    DriverManager = 5,
    Diagnostics = 6
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IControllerManager _controllerManager;
    private readonly IProfileManager _profileManager;
    private readonly IApplicationSettingsService _settingsService;
    private readonly DispatcherTimer _uiRefreshTimer;
    private long _reportCounter;
    private bool _disposed;

    public MainViewModel(
        IControllerManager controllerManager,
        IProfileManager profileManager,
        IApplicationSettingsService settingsService,
        DashboardViewModel dashboard,
        ControllerTesterViewModel tester,
        MappingViewModel mapping,
        ProfilesViewModel profiles,
        SettingsViewModel settings,
        DriverManagerViewModel driverManager,
        DiagnosticsViewModel diagnostics)
    {
        _controllerManager = controllerManager;
        _profileManager = profileManager;
        _settingsService = settingsService;
        Dashboard = dashboard;
        Tester = tester;
        Mapping = mapping;
        Profiles = profiles;
        Settings = settings;
        DriverManager = driverManager;
        Diagnostics = diagnostics;

        _controllerManager.InputStateUpdated += OnInputStateUpdated;

        CurrentViewModel = Dashboard;
        _uiRefreshTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _uiRefreshTimer.Tick += OnUiTick;
        _uiRefreshTimer.Start();
    }

    public DashboardViewModel Dashboard { get; }
    public ControllerTesterViewModel Tester { get; }
    public MappingViewModel Mapping { get; }
    public ProfilesViewModel Profiles { get; }
    public SettingsViewModel Settings { get; }
    public DriverManagerViewModel DriverManager { get; }
    public DiagnosticsViewModel Diagnostics { get; }

    [ObservableProperty] private AppPage _selectedPage = AppPage.Dashboard;
    [ObservableProperty] private ObservableObject _currentViewModel;

    [RelayCommand]
    private async Task NavigateAsync(AppPage page)
    {
        SelectedPage = page;
        CurrentViewModel = page switch
        {
            AppPage.Dashboard => Dashboard,
            AppPage.ControllerTester => Tester,
            AppPage.Mapping => Mapping,
            AppPage.Profiles => Profiles,
            AppPage.Settings => Settings,
            AppPage.DriverManager => DriverManager,
            AppPage.Diagnostics => Diagnostics,
            _ => Dashboard
        };

        switch (page)
        {
            case AppPage.Dashboard:
                await Dashboard.RefreshStatusCommand.ExecuteAsync(null);
                break;
            case AppPage.Mapping:
                Mapping.LoadFromProfile(_profileManager.ActiveProfile);
                break;
            case AppPage.Profiles:
                await Profiles.LoadProfilesCommand.ExecuteAsync(null);
                break;
            case AppPage.Settings:
                Settings.LoadFromSettings(_settingsService.Current);
                break;
            case AppPage.DriverManager:
                await DriverManager.RefreshAllCommand.ExecuteAsync(null);
                break;
            case AppPage.Diagnostics:
                await Diagnostics.RefreshDiagnosticsCommand.ExecuteAsync(null);
                break;
        }
    }

    private void OnInputStateUpdated(object? sender, ControllerState state)
    {
        if (state.IsConnected)
        {
            Interlocked.Increment(ref _reportCounter);
        }
    }

    private void OnUiTick(object? sender, EventArgs e)
    {
        var count = Interlocked.Read(ref _reportCounter);
        if (SelectedPage == AppPage.Dashboard)
        {
            Dashboard.RefreshSnapshot(count);
        }
        else if (SelectedPage == AppPage.ControllerTester)
        {
            Tester.RefreshSnapshot();
        }
        else if (SelectedPage == AppPage.Diagnostics)
        {
            Diagnostics.UpdateReportCount(count);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _uiRefreshTimer.Stop();
        _uiRefreshTimer.Tick -= OnUiTick;
        _controllerManager.InputStateUpdated -= OnInputStateUpdated;
    }
}
