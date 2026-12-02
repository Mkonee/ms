using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Interfaces;
using StadiaController.Infrastructure.Logging;
using StadiaController.Input.Discovery;
using StadiaController.Input.DualShock4;
using StadiaController.Input.Stadia;
using StadiaController.Mapping.Engine;
using StadiaController.Mapping.Validation;
using StadiaController.Output.Backends;
using StadiaController.Output.Manager;
using StadiaController.Services.Diagnostics;
using StadiaController.Services.Drivers;
using StadiaController.Services.HidHide;
using StadiaController.Services.Orchestration;
using StadiaController.Services.Profiles;
using StadiaController.Services.Selection;
using StadiaController.Services.Settings;

namespace StadiaController.Services.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddStadiaControllerServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Bounded rotating logging
        var logProvider = new BoundedRotatingLoggerProvider();
        services.AddSingleton(logProvider);
        services.AddSingleton<IBoundedLogReader>(logProvider);
        services.AddSingleton<ILoggerProvider>(logProvider);

        // Mapping
        services.AddSingleton<MappingValidator>();
        services.AddSingleton<IMappingEngine, MappingEngine>();

        // Input discovery, parsers, normalizers, and separate USB/BT providers
        services.AddSingleton<IControllerDeviceDiscovery, HidControllerDeviceDiscovery>();

        services.AddSingleton<StadiaReportParser>();
        services.AddSingleton<StadiaStateNormalizer>();
        services.AddSingleton<IControllerReportParser>(sp => sp.GetRequiredService<StadiaReportParser>());
        services.AddSingleton<IControllerStateNormalizer>(sp => sp.GetRequiredService<StadiaStateNormalizer>());
        services.AddSingleton<IControllerInputProvider, StadiaUsbInputProvider>();
        services.AddSingleton<IControllerInputProvider, StadiaBluetoothInputProvider>();

        services.AddSingleton<DualShock4UsbReportParser>();
        services.AddSingleton<DualShock4BluetoothReportParser>();
        services.AddSingleton<DualShock4StateNormalizer>();
        services.AddSingleton<IControllerReportParser>(sp => sp.GetRequiredService<DualShock4UsbReportParser>());
        services.AddSingleton<IControllerReportParser>(sp => sp.GetRequiredService<DualShock4BluetoothReportParser>());
        services.AddSingleton<IControllerStateNormalizer>(sp => sp.GetRequiredService<DualShock4StateNormalizer>());
        services.AddSingleton<IControllerInputProvider, DualShock4UsbInputProvider>();
        services.AddSingleton<IControllerInputProvider, DualShock4BluetoothInputProvider>();

        // Virtual Output & ViGEmBackend
        services.AddSingleton<IVirtualControllerBackend, ViGEmBackend>();
        services.AddSingleton<IVirtualControllerManager, VirtualControllerManager>();

        // Orchestration & Platform Services
        services.AddSingleton<IInputSelectionService, InputSelectionService>();
        services.AddSingleton<IProfileManager>(sp => new ProfileManager(
            sp.GetRequiredService<MappingValidator>(),
            sp.GetRequiredService<ILogger<ProfileManager>>()));
        services.AddSingleton<IApplicationSettingsService>(sp => new ApplicationSettingsService(
            sp.GetRequiredService<ILogger<ApplicationSettingsService>>()));
        services.AddSingleton<IDriverManager, DriverManager>();
        services.AddSingleton<IHidHideService, HidHideService>();
        services.AddSingleton<IDiagnosticsService, DiagnosticsService>();
        services.AddSingleton<IControllerManager, ControllerManager>();

        return services;
    }
}
