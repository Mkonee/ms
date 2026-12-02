using StadiaController.Core.Enums;
using StadiaController.Core.Models;
using StadiaController.Input.DualShock4;
using StadiaController.Input.Stadia;
using Xunit;

namespace StadiaController.Tests;

[Trait("Category", "SyntheticFixture")]
public sealed class ParserAndNormalizerTests
{
    [Fact]
    public void StadiaParserAndNormalizer_DecodesNeutralAndButtonsCorrectly()
    {
        var parser = new StadiaReportParser();
        var normalizer = new StadiaStateNormalizer();

        // Synthetic 10-byte Stadia report: ReportId 0x03, dpad=8 (neutral), b0=0x03 (Capture+Assistant), b1=0x40 (A), sticks=0x80, LT=0xFF, RT=0x00
        byte[] frame = [0x03, 0x08, 0x03, 0x40, 0x80, 0x80, 0x80, 0x80, 0xFF, 0x00];

        Assert.True(parser.TryParse(ConnectionTransport.Usb, frame, DateTimeOffset.UtcNow, out var raw));
        Assert.NotNull(raw);

        var state = normalizer.Normalize(raw!);
        Assert.True(state.IsConnected);
        Assert.Equal(ControllerType.Stadia, state.ControllerType);
        Assert.True(state.Buttons.HasFlag(ControllerButton.South));
        Assert.True(state.Buttons.HasFlag(ControllerButton.Assistant));
        Assert.True(state.Buttons.HasFlag(ControllerButton.Capture));
        Assert.Equal(0f, state.LeftStickX);
        Assert.Equal(0f, state.LeftStickY);
        Assert.Equal(1f, state.LeftTrigger);
        Assert.Equal(0f, state.RightTrigger);
        Assert.Null(state.BatteryPercentage);
        Assert.Null(state.Motion);
        Assert.Null(state.Touchpad);
        Assert.False(state.Capabilities.HasTouchpad);
        Assert.False(state.Capabilities.HasMotionSensors);
    }

    [Fact]
    public void DualShock4UsbParser_DecodesExtendedTelemetryWhen64BytesPresent()
    {
        var parser = new DualShock4UsbReportParser();
        var normalizer = new DualShock4StateNormalizer();

        var frame = new byte[64];
        frame[0] = 0x01;
        frame[1] = 0x80;
        frame[2] = 0x80;
        frame[3] = 0x80;
        frame[4] = 0x80;
        frame[5] = 0x28; // Cross (0x20) + D-pad Neutral (0x08)
        frame[6] = 0x01; // L1
        frame[7] = 0x02; // Touchpad Click
        frame[8] = 0x80; // L2 ~0.5
        frame[9] = 0xFF; // R2 1.0
        frame[30] = 0x18; // Cable connected (0x10) + level 8 (80%)
        frame[35] = 0x01; // Finger 1 active (bit 7 == 0)

        Assert.True(parser.TryParse(ConnectionTransport.Usb, frame, DateTimeOffset.UtcNow, out var raw));
        var state = normalizer.Normalize(raw!);

        Assert.True(state.IsConnected);
        Assert.True(state.Buttons.HasFlag(ControllerButton.South));
        Assert.True(state.Buttons.HasFlag(ControllerButton.LeftShoulder));
        Assert.True(state.Buttons.HasFlag(ControllerButton.TouchpadClick));
        Assert.True(state.Capabilities.HasMotionSensors);
        Assert.True(state.Capabilities.HasTouchpad);
        Assert.True(state.Capabilities.HasBatteryTelemetry);
        Assert.Equal((byte)80, state.BatteryPercentage);
        Assert.True(state.IsCharging);
        Assert.NotNull(state.Touchpad);
        Assert.True(state.Touchpad!.Value.Finger1.IsActive);
    }

    [Fact]
    public void DualShock4BluetoothParser_ShortBasicReport_DoesNotFabricateSensors()
    {
        var parser = new DualShock4BluetoothReportParser();
        var normalizer = new DualShock4StateNormalizer();

        // Synthetic 10-byte basic Bluetooth HID report (0x01)
        byte[] basicBt = [0x01, 0x80, 0x80, 0x80, 0x80, 0x48, 0x00, 0x00, 0x00, 0xFF];

        Assert.True(parser.TryParse(ConnectionTransport.Bluetooth, basicBt, DateTimeOffset.UtcNow, out var raw));
        var state = normalizer.Normalize(raw!);

        Assert.True(state.IsConnected);
        Assert.True(state.Buttons.HasFlag(ControllerButton.East)); // Circle (0x40)
        Assert.False(state.Capabilities.HasMotionSensors);
        Assert.False(state.Capabilities.HasTouchpad);
        Assert.False(state.Capabilities.HasBatteryTelemetry);
        Assert.Null(state.Motion);
        Assert.Null(state.Touchpad);
        Assert.Null(state.BatteryPercentage);
    }

    [Fact]
    public void DualShock4BluetoothParser_Extended78ByteReport_OffsetsPayloadProperly()
    {
        var parser = new DualShock4BluetoothReportParser();
        var normalizer = new DualShock4StateNormalizer();

        var extendedBt = new byte[78];
        extendedBt[0] = 0x11;
        extendedBt[1] = 0xC0;
        extendedBt[2] = 0x00;
        extendedBt[3] = 0x80; // LX
        extendedBt[4] = 0x80; // LY
        extendedBt[5] = 0x80; // RX
        extendedBt[6] = 0x80; // RY
        extendedBt[7] = 0x88; // Triangle (0x80) + D-pad neutral (8)
        extendedBt[10] = 0xFF; // L2
        extendedBt[32] = 0x05; // Battery 50%, not charging

        Assert.True(parser.TryParse(ConnectionTransport.Bluetooth, extendedBt, DateTimeOffset.UtcNow, out var raw));
        var state = normalizer.Normalize(raw!);

        Assert.True(state.Buttons.HasFlag(ControllerButton.North));
        Assert.Equal(1f, state.LeftTrigger);
        Assert.True(state.Capabilities.HasBatteryTelemetry);
        Assert.Equal((byte)50, state.BatteryPercentage);
        Assert.False(state.IsCharging);
    }
}
