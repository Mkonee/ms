using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StadiaController.App.Services;
using StadiaController.App.ViewModels;
using StadiaController.Core.Interfaces;
using StadiaController.Services.DependencyInjection;

namespace StadiaController.App;

public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            var builder = Host.CreateApplicationBuilder(e.Args);
            builder.Services.AddStadiaControllerServices();
            builder.Services.AddSingleton<IUserInteractionService, WpfUserInteractionService>();

            builder.Services.AddSingleton<DashboardViewModel>();
            builder.Services.AddSingleton<ControllerTesterViewModel>();
            builder.Services.AddSingleton<MappingViewModel>();
            builder.Services.AddSingleton<ProfilesViewModel>();
            builder.Services.AddSingleton<SettingsViewModel>();
            builder.Services.AddSingleton<DriverManagerViewModel>();
            builder.Services.AddSingleton<DiagnosticsViewModel>();
            builder.Services.AddSingleton<MainViewModel>();
            builder.Services.AddSingleton<MainWindow>();

            _host = builder.Build();
            await _host.StartAsync();

            var settingsService = _host.Services.GetRequiredService<IApplicationSettingsService>();
            var settings = await settingsService.LoadAsync();

            var profileManager = _host.Services.GetRequiredService<IProfileManager>();
            await profileManager.LoadAllAsync();
            var startupProfileId = !string.IsNullOrWhiteSpace(settings.DefaultProfileId)
                ? settings.DefaultProfileId
                : settings.ActiveProfileId;
            try
            {
                await profileManager.SetActiveProfileAsync(startupProfileId);
            }
            catch
            {
                try
                {
                    await profileManager.SetActiveProfileAsync(settings.ActiveProfileId);
                }
                catch
                {
                    await profileManager.SetActiveProfileAsync("default");
                }
            }

            var selection = _host.Services.GetRequiredService<IInputSelectionService>();
            await selection.SetModeAsync(settings.InputSelectionMode);
            await selection.SelectDeviceAsync(settings.PreferredDeviceId);

            var virtualOutput = _host.Services.GetRequiredService<IVirtualControllerManager>();
            await virtualOutput.SwitchOutputTypeAsync(settings.PreferredOutputType);

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();

            var dashboard = _host.Services.GetRequiredService<DashboardViewModel>();
            await dashboard.RefreshStatusCommand.ExecuteAsync(null);

            if (settings.AutoStartBridgeOnLaunch)
            {
                var controllerManager = _host.Services.GetRequiredService<IControllerManager>();
                await controllerManager.StartAsync();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Stadia Controller Advanced failed during startup: {ex.Message}",
                "Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try
            {
                var mainVm = _host.Services.GetService<MainViewModel>();
                mainVm?.Dispose();

                var controllerManager = _host.Services.GetService<IControllerManager>();
                if (controllerManager is not null)
                {
                    await controllerManager.StopAsync();
                }

                await _host.StopAsync(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // Best-effort graceful shutdown
            }
            finally
            {
                _host.Dispose();
                _host = null;
            }
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var logger = _host?.Services.GetService<ILogger<App>>();
        logger?.LogError(e.Exception, "Unhandled UI dispatcher exception.");
        MessageBox.Show(
            $"An unexpected error occurred: {e.Exception.Message}",
            "Stadia Controller Advanced",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }
}
