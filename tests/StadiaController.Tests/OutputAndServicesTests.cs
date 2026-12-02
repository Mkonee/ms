using Microsoft.Extensions.Logging.Abstractions;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Mapping.Validation;
using StadiaController.Output.Manager;
using StadiaController.Output.Translation;
using StadiaController.Services.Drivers;
using StadiaController.Services.HidHide;
using StadiaController.Services.Profiles;
using StadiaController.Services.Selection;
using Xunit;

namespace StadiaController.Tests;

[Trait("Category", "SyntheticFixture")]
public sealed class OutputAndServicesTests
{
    [Fact]
    public void VirtualReportTranslator_DoesNotFabricateTouchpadClickFromStadia()
    {
        var output = new MappedControllerOutput(
            VirtualControllerType.DualShock4,
            IsActive: true,
            ControllerButton.South | ControllerButton.TouchpadClick,
            LeftStickX: 0f,
            LeftStickY: 0f,
            RightStickX: 0f,
            RightStickY: 0f,
            LeftTrigger: 0f,
            RightTrigger: 1f,
            Array.Empty<TriggeredSpecialAction>(),
            SourceCapabilities: new ControllerCapabilities(
                HasAnalogTriggers: true,
                HasRumble: true,
                HasLightbar: false,
                HasTouchpad: false,
                HasMotionSensors: false,
                HasBatteryTelemetry: false,
                HasAssistantAndCaptureButtons: true));

        var ds4 = VirtualReportTranslator.ToDs4Report(output);
        Assert.Equal((byte)0, ds4.bSpecial & 0x02); // Touchpad bit stays clear when source lacks touchpad
        Assert.Equal(255, ds4.bTriggerR);
    }

    [Fact]
    public async Task VirtualControllerManager_SwitchesOutputsInStrictOrder()
    {
        var fakeBackend = new RecordingVirtualBackend();
        await using var manager = new VirtualControllerManager(fakeBackend, NullLogger<VirtualControllerManager>.Instance);

        await manager.EnsureConnectedAsync();
        await manager.SwitchOutputTypeAsync(VirtualControllerType.DualShock4);

        Assert.Equal(VirtualControllerType.DualShock4, manager.SelectedOutputType);
        Assert.Equal(
            [
                "Connect:Xbox360",
                "SubmitNeutral:Xbox360",
                "Disconnect",
                "Connect:DualShock4"
            ],
            fakeBackend.Events);
    }

    [Fact]
    public async Task InputSelectionService_EnforcesSingleSelectionAndManualMissReturnsNull()
    {
        var svc = new InputSelectionService(NullLogger<InputSelectionService>.Instance);

        var stadiaUsb = new ControllerDeviceInfo("stadia-1", "path1", "USB\\VID_18D1&PID_9400\\1", 0x18D1, 0x9400, "Stadia", null, ControllerType.Stadia, ConnectionTransport.Usb, 11, 5);
        var ds4Bt = new ControllerDeviceInfo("ds4-1", "path2", "BTHENUM\\VID_054C&PID_09CC\\1", 0x054C, 0x09CC, "DS4", null, ControllerType.DualShock4, ConnectionTransport.Bluetooth, 78, 78);

        var autoChosen = await svc.EvaluateSelectionAsync([ds4Bt, stadiaUsb]);
        Assert.Equal("stadia-1", autoChosen?.DeviceId);

        await svc.SetModeAsync(InputSelectionMode.DualShock4Only);
        var ds4Only = await svc.EvaluateSelectionAsync([ds4Bt, stadiaUsb]);
        Assert.Equal("ds4-1", ds4Only?.DeviceId);

        await svc.SetModeAsync(InputSelectionMode.Manual);
        await svc.SelectDeviceAsync("non-existent-id");
        var manualMiss = await svc.EvaluateSelectionAsync([ds4Bt, stadiaUsb]);
        Assert.Null(manualMiss);
    }

    [Fact]
    public async Task HidHideService_RejectsMissingConsentAndVirtualDeviceIds()
    {
        var svc = new HidHideService(NullLogger<HidHideService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.HideDeviceAsync("USB\\VID_18D1&PID_9400\\123", userConfirmedConsent: false));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.HideDeviceAsync("ROOT\\VIGEMBUS\\0000", userConfirmedConsent: true));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            svc.HideDeviceAsync("USB\\*", userConfirmedConsent: true));
    }

    [Fact]
    public async Task DriverManager_ReportsUnavailableWhenBackendUnavailable()
    {
        var unavailableBackend = new RecordingVirtualBackend
        {
            StatusOverride = new DriverStatus(
                "ViGEmBus",
                DriverAvailabilityState.NotInstalled,
                null,
                ServiceRunning: false,
                CanCreateVirtualTarget: false,
                Message: "Driver not installed",
                IsLegacyTechnology: true,
                Warnings: ["Legacy driver"])
        };

        var mgr = new DriverManager(unavailableBackend, NullLogger<DriverManager>.Instance);
        var status = await mgr.CheckStatusAsync(probeVirtualTargetCreation: true);
        Assert.Equal(DriverAvailabilityState.NotInstalled, status.State);
        Assert.False(status.CanCreateVirtualTarget);
    }

    [Fact]
    public async Task ProfileManager_EnforcesOverwriteGuardAndPersistsValidProfiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"StadiaTests_{Guid.NewGuid():N}");
        try
        {
            var mgr = new ProfileManager(new MappingValidator(), NullLogger<ProfileManager>.Instance, tempDir);
            var custom = ControllerProfile.CreateDefault() with { Id = "fps", Name = "FPS Profile" };

            await mgr.SaveAsync(custom, confirmOverwrite: false);
            await Assert.ThrowsAsync<IOException>(() => mgr.SaveAsync(custom, confirmOverwrite: false));
            await mgr.SaveAsync(custom with { Name = "FPS Updated" }, confirmOverwrite: true);

            var all = await mgr.LoadAllAsync();
            Assert.Contains(all, p => p.Id == "fps" && p.Name == "FPS Updated");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed class RecordingVirtualBackend : IVirtualControllerBackend
    {
        public List<string> Events { get; } = new();
        public DriverStatus? StatusOverride { get; init; }
        public string BackendName => "FakeBackend";
        public bool IsLegacyTechnology => true;
        public VirtualControllerType? ActiveTargetType { get; private set; }
        public bool IsConnected => ActiveTargetType.HasValue;
        public event EventHandler<RumbleState>? RumbleReceived { add { } remove { } }

        public Task<DriverStatus> GetStatusAsync(bool probeVirtualTargetCreation = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(StatusOverride ?? new DriverStatus("Fake", DriverAvailabilityState.Available, "1.0", true, true, "OK", true, []));

        public VirtualOutputCapabilities DescribeCapabilities(VirtualControllerType targetType, ControllerCapabilities sourceCapabilities) =>
            new(targetType, true, false, false, false, "Fake");

        public Task ConnectAsync(VirtualControllerType targetType, CancellationToken cancellationToken = default)
        {
            ActiveTargetType = targetType;
            Events.Add($"Connect:{targetType}");
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            ActiveTargetType = null;
            Events.Add("Disconnect");
            return Task.CompletedTask;
        }

        public Task SubmitStateAsync(MappedControllerOutput state, CancellationToken cancellationToken = default)
        {
            if (!state.IsActive)
            {
                Events.Add($"SubmitNeutral:{state.TargetType}");
            }
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
