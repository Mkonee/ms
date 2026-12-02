using System.Buffers.Binary;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Input.DualShock4;

public sealed class DualShock4UsbReportParser : IControllerReportParser
{
    public const byte UsbInputReportId = 0x01;
    public const int MinimumLength = 10;
    public const int StandardUsbLength = 64;

    public ControllerType SupportedType => ControllerType.DualShock4;

    public bool CanParse(ConnectionTransport transport, ReadOnlySpan<byte> payload) =>
        transport == ConnectionTransport.Usb &&
        payload.Length >= MinimumLength &&
        payload[0] == UsbInputReportId;

    public bool TryParse(
        ConnectionTransport transport,
        ReadOnlySpan<byte> payload,
        DateTimeOffset receivedUtc,
        out RawControllerReport? report)
    {
        if (!CanParse(transport, payload))
        {
            report = null;
            return false;
        }

        report = new RawControllerReport(
            ControllerType.DualShock4,
            ConnectionTransport.Usb,
            payload.ToArray(),
            receivedUtc);
        return true;
    }

    internal static ControllerState DecodeUsbPayload(ReadOnlySpan<byte> data, DateTimeOffset timestampUtc)
    {
        if (data.Length < MinimumLength || data[0] != UsbInputReportId)
        {
            return ControllerState.Neutral;
        }

        return DualShock4PayloadDecoder.DecodeCoreOffset(
            data,
            coreOffset: 1,
            ConnectionTransport.Usb,
            hasExtendedTelemetry: data.Length >= StandardUsbLength,
            timestampUtc);
    }
}

public sealed class DualShock4BluetoothReportParser : IControllerReportParser
{
    public const byte BtExtendedReportId = 0x11;
    public const byte BtBasicReportId = 0x01;
    public const int BtExtendedLength = 78;
    public const int BtBasicMinimumLength = 10;

    public ControllerType SupportedType => ControllerType.DualShock4;

    public bool CanParse(ConnectionTransport transport, ReadOnlySpan<byte> payload)
    {
        if (transport != ConnectionTransport.Bluetooth || payload.Length < BtBasicMinimumLength)
        {
            return false;
        }

        if (payload[0] == BtExtendedReportId)
        {
            return payload.Length >= BtExtendedLength;
        }

        return payload[0] == BtBasicReportId;
    }

    public bool TryParse(
        ConnectionTransport transport,
        ReadOnlySpan<byte> payload,
        DateTimeOffset receivedUtc,
        out RawControllerReport? report)
    {
        if (!CanParse(transport, payload))
        {
            report = null;
            return false;
        }

        report = new RawControllerReport(
            ControllerType.DualShock4,
            ConnectionTransport.Bluetooth,
            payload.ToArray(),
            receivedUtc);
        return true;
    }

    internal static ControllerState DecodeBluetoothPayload(ReadOnlySpan<byte> data, DateTimeOffset timestampUtc)
    {
        if (data.Length < BtBasicMinimumLength)
        {
            return ControllerState.Neutral;
        }

        if (data[0] == BtExtendedReportId && data.Length >= BtExtendedLength)
        {
            // Extended Bluetooth report shifts core DS4 payload by +2 bytes after [0x11, flags, 0x00]
            return DualShock4PayloadDecoder.DecodeCoreOffset(
                data,
                coreOffset: 3,
                ConnectionTransport.Bluetooth,
                hasExtendedTelemetry: true,
                timestampUtc);
        }

        if (data[0] == BtBasicReportId)
        {
            // Basic Bluetooth HID mode: sticks/buttons/triggers only; motion, touchpad & battery unavailable
            return DualShock4PayloadDecoder.DecodeCoreOffset(
                data,
                coreOffset: 1,
                ConnectionTransport.Bluetooth,
                hasExtendedTelemetry: false,
                timestampUtc);
        }

        return ControllerState.Neutral;
    }
}

internal static class DualShock4PayloadDecoder
{
    public static ControllerState DecodeCoreOffset(
        ReadOnlySpan<byte> data,
        int coreOffset,
        ConnectionTransport transport,
        bool hasExtendedTelemetry,
        DateTimeOffset timestampUtc)
    {
        if (data.Length < coreOffset + 9)
        {
            return ControllerState.Neutral;
        }

        var lx = NormalizeStick(data[coreOffset + 0], invertY: false);
        var ly = NormalizeStick(data[coreOffset + 1], invertY: true);
        var rx = NormalizeStick(data[coreOffset + 2], invertY: false);
        var ry = NormalizeStick(data[coreOffset + 3], invertY: true);

        var b0 = data[coreOffset + 4];
        var b1 = data[coreOffset + 5];
        var b2 = data[coreOffset + 6];

        var lt = data[coreOffset + 7] / 255f;
        var rt = data[coreOffset + 8] / 255f;

        var buttons = ControllerButton.None;

        var dpad = b0 & 0x0F;
        switch (dpad)
        {
            case 0: buttons |= ControllerButton.DpadUp; break;
            case 1: buttons |= ControllerButton.DpadUp | ControllerButton.DpadRight; break;
            case 2: buttons |= ControllerButton.DpadRight; break;
            case 3: buttons |= ControllerButton.DpadRight | ControllerButton.DpadDown; break;
            case 4: buttons |= ControllerButton.DpadDown; break;
            case 5: buttons |= ControllerButton.DpadDown | ControllerButton.DpadLeft; break;
            case 6: buttons |= ControllerButton.DpadLeft; break;
            case 7: buttons |= ControllerButton.DpadLeft | ControllerButton.DpadUp; break;
            default: break;
        }

        if ((b0 & 0x10) != 0) buttons |= ControllerButton.West;          // Square
        if ((b0 & 0x20) != 0) buttons |= ControllerButton.South;         // Cross
        if ((b0 & 0x40) != 0) buttons |= ControllerButton.East;          // Circle
        if ((b0 & 0x80) != 0) buttons |= ControllerButton.North;         // Triangle

        if ((b1 & 0x01) != 0) buttons |= ControllerButton.LeftShoulder;  // L1
        if ((b1 & 0x02) != 0) buttons |= ControllerButton.RightShoulder; // R1
        if ((b1 & 0x10) != 0) buttons |= ControllerButton.Back | ControllerButton.Capture; // Share
        if ((b1 & 0x20) != 0) buttons |= ControllerButton.Start;         // Options
        if ((b1 & 0x40) != 0) buttons |= ControllerButton.LeftThumb;     // L3
        if ((b1 & 0x80) != 0) buttons |= ControllerButton.RightThumb;    // R3

        if ((b2 & 0x01) != 0) buttons |= ControllerButton.Guide;         // PS
        if ((b2 & 0x02) != 0) buttons |= ControllerButton.TouchpadClick; // Touchpad Click

        MotionSample? motion = null;
        TouchpadSample? touchpad = null;
        byte? batteryPct = null;
        var isCharging = false;
        var hasMotion = false;
        var hasTouchpad = false;
        var hasBattery = false;

        if (hasExtendedTelemetry && data.Length >= coreOffset + 42)
        {
            // Gyro & Accel: 16-bit signed little-endian at coreOffset+12..coreOffset+23
            var gyroX = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 12, 2));
            var gyroY = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 14, 2));
            var gyroZ = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 16, 2));
            var accelX = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 18, 2));
            var accelY = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 20, 2));
            var accelZ = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(coreOffset + 22, 2));

            motion = new MotionSample(
                gyroX / 32768f,
                gyroY / 32768f,
                gyroZ / 32768f,
                accelX / 8192f,
                accelY / 8192f,
                accelZ / 8192f);
            hasMotion = true;

            // Battery byte at coreOffset + 29
            var batteryByte = data[coreOffset + 29];
            isCharging = (batteryByte & 0x10) != 0;
            var level = batteryByte & 0x0F;
            batteryPct = (byte)Math.Clamp(level * 10, 0, 100);
            hasBattery = true;

            // Touchpad packet 0: Finger 1 at coreOffset+34..37, Finger 2 at coreOffset+38..41
            var f1 = DecodeTouchPoint(data.Slice(coreOffset + 34, 4));
            var f2 = DecodeTouchPoint(data.Slice(coreOffset + 38, 4));
            touchpad = new TouchpadSample(f1, f2, IsClicked: (b2 & 0x02) != 0);
            hasTouchpad = true;
        }

        var capabilities = new ControllerCapabilities(
            HasAnalogTriggers: true,
            HasRumble: true,
            HasLightbar: true,
            HasTouchpad: hasTouchpad,
            HasMotionSensors: hasMotion,
            HasBatteryTelemetry: hasBattery,
            HasAssistantAndCaptureButtons: false);

        return new ControllerState(
            ControllerType.DualShock4,
            transport,
            IsConnected: true,
            buttons,
            lx,
            ly,
            rx,
            ry,
            lt,
            rt,
            batteryPct,
            isCharging,
            timestampUtc,
            motion,
            touchpad,
            capabilities);
    }

    private static TouchpadPoint DecodeTouchPoint(ReadOnlySpan<byte> slice)
    {
        var rawTracking = slice[0];
        var isActive = (rawTracking & 0x80) == 0;
        var trackingId = (byte)(rawTracking & 0x7F);
        var x = (ushort)(slice[1] | ((slice[2] & 0x0F) << 8));
        var y = (ushort)(((slice[2] & 0xF0) >> 4) | (slice[3] << 4));
        return new TouchpadPoint(isActive, trackingId, x, y);
    }

    private static float NormalizeStick(byte raw, bool invertY)
    {
        var centered = (raw - 127.5f) / 127.5f;
        if (MathF.Abs(centered) < (1f / 255f))
        {
            centered = 0f;
        }
        return Math.Clamp(invertY ? -centered : centered, -1f, 1f);
    }
}
