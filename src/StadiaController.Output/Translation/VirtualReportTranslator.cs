using StadiaController.Core.Enums;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Native;
using StadiaController.Mapping.Processors;

namespace StadiaController.Output.Translation;

public static class VirtualReportTranslator
{
    public static XusbReportNative ToXusbReport(MappedControllerOutput output)
    {
        if (!output.IsActive)
        {
            return default;
        }

        ushort buttons = 0;
        var b = output.Buttons;

        if (b.HasFlag(ControllerButton.DpadUp)) buttons |= 1 << 0;
        if (b.HasFlag(ControllerButton.DpadDown)) buttons |= 1 << 1;
        if (b.HasFlag(ControllerButton.DpadLeft)) buttons |= 1 << 2;
        if (b.HasFlag(ControllerButton.DpadRight)) buttons |= 1 << 3;
        if (b.HasFlag(ControllerButton.Start)) buttons |= 1 << 4;
        if (b.HasFlag(ControllerButton.Back)) buttons |= 1 << 5;
        if (b.HasFlag(ControllerButton.LeftThumb)) buttons |= 1 << 6;
        if (b.HasFlag(ControllerButton.RightThumb)) buttons |= 1 << 7;
        if (b.HasFlag(ControllerButton.LeftShoulder)) buttons |= 1 << 8;
        if (b.HasFlag(ControllerButton.RightShoulder)) buttons |= 1 << 9;
        if (b.HasFlag(ControllerButton.Guide)) buttons |= 1 << 10;
        if (b.HasFlag(ControllerButton.South)) buttons |= 1 << 12;
        if (b.HasFlag(ControllerButton.East)) buttons |= 1 << 13;
        if (b.HasFlag(ControllerButton.West)) buttons |= 1 << 14;
        if (b.HasFlag(ControllerButton.North)) buttons |= 1 << 15;

        return new XusbReportNative
        {
            wButtons = buttons,
            bLeftTrigger = TriggerProcessor.ToByte(output.LeftTrigger),
            bRightTrigger = TriggerProcessor.ToByte(output.RightTrigger),
            sThumbLX = StickProcessor.ToInt16(output.LeftStickX),
            sThumbLY = StickProcessor.ToInt16(output.LeftStickY),
            sThumbRX = StickProcessor.ToInt16(output.RightStickX),
            sThumbRY = StickProcessor.ToInt16(output.RightStickY)
        };
    }

    public static Ds4ReportNative ToDs4Report(MappedControllerOutput output)
    {
        if (!output.IsActive)
        {
            return new Ds4ReportNative
            {
                bThumbLX = 0x80,
                bThumbLY = 0x80,
                bThumbRX = 0x80,
                bThumbRY = 0x80,
                wButtons = 0x0008 // D-pad neutral
            };
        }

        var b = output.Buttons;
        ushort dpad = EncodeDs4DpadHat(b);
        ushort buttons = dpad;

        if (b.HasFlag(ControllerButton.West)) buttons |= 1 << 4;           // Square
        if (b.HasFlag(ControllerButton.South)) buttons |= 1 << 5;          // Cross
        if (b.HasFlag(ControllerButton.East)) buttons |= 1 << 6;           // Circle
        if (b.HasFlag(ControllerButton.North)) buttons |= 1 << 7;          // Triangle
        if (b.HasFlag(ControllerButton.LeftShoulder)) buttons |= 1 << 8;   // L1
        if (b.HasFlag(ControllerButton.RightShoulder)) buttons |= 1 << 9;  // R1
        if (output.LeftTrigger >= 0.5f) buttons |= 1 << 10;                // L2 digital
        if (output.RightTrigger >= 0.5f) buttons |= 1 << 11;               // R2 digital
        if (b.HasFlag(ControllerButton.Back)) buttons |= 1 << 12;          // Share
        if (b.HasFlag(ControllerButton.Start)) buttons |= 1 << 13;         // Options
        if (b.HasFlag(ControllerButton.LeftThumb)) buttons |= 1 << 14;     // L3
        if (b.HasFlag(ControllerButton.RightThumb)) buttons |= 1 << 15;    // R3

        byte special = 0;
        if (b.HasFlag(ControllerButton.Guide)) special |= 1 << 0;          // PS
        if (b.HasFlag(ControllerButton.TouchpadClick) &&
            output.SourceCapabilities.HasTouchpad)
        {
            special |= 1 << 1; // Only forward TouchpadClick when source hardware supports touchpad
        }

        return new Ds4ReportNative
        {
            bThumbLX = ToDs4AxisByte(output.LeftStickX, invert: false),
            bThumbLY = ToDs4AxisByte(output.LeftStickY, invert: true),
            bThumbRX = ToDs4AxisByte(output.RightStickX, invert: false),
            bThumbRY = ToDs4AxisByte(output.RightStickY, invert: true),
            wButtons = buttons,
            bSpecial = special,
            bTriggerL = TriggerProcessor.ToByte(output.LeftTrigger),
            bTriggerR = TriggerProcessor.ToByte(output.RightTrigger)
        };
    }

    private static ushort EncodeDs4DpadHat(ControllerButton b)
    {
        var up = b.HasFlag(ControllerButton.DpadUp);
        var down = b.HasFlag(ControllerButton.DpadDown);
        var left = b.HasFlag(ControllerButton.DpadLeft);
        var right = b.HasFlag(ControllerButton.DpadRight);

        if (up && right) return 1;
        if (right && down) return 3;
        if (down && left) return 5;
        if (left && up) return 7;
        if (up) return 0;
        if (right) return 2;
        if (down) return 4;
        if (left) return 6;
        return 8;
    }

    private static byte ToDs4AxisByte(float normalized, bool invert)
    {
        var value = Math.Clamp(invert ? -normalized : normalized, -1f, 1f);
        var scaled = (int)Math.Round(((value + 1f) * 0.5f) * 255f);
        return (byte)Math.Clamp(scaled, 0, 255);
    }
}
