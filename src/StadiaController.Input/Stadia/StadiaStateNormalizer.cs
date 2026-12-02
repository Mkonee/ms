using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Input.Stadia;

public sealed class StadiaStateNormalizer : IControllerStateNormalizer
{
    public ControllerType SupportedType => ControllerType.Stadia;

    public ControllerState Normalize(RawControllerReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var data = report.Payload.Span;
        if (data.Length < StadiaReportParser.MinimumReportLength || data[0] != StadiaReportParser.InputReportId)
        {
            return ControllerState.Neutral;
        }

        var dpad = data[1];
        var b0 = data[2];
        var b1 = data[3];

        var buttons = ControllerButton.None;

        if ((b1 & 0b0100_0000) != 0) buttons |= ControllerButton.South;         // A
        if ((b1 & 0b0010_0000) != 0) buttons |= ControllerButton.East;          // B
        if ((b1 & 0b0001_0000) != 0) buttons |= ControllerButton.West;          // X
        if ((b1 & 0b0000_1000) != 0) buttons |= ControllerButton.North;         // Y
        if ((b1 & 0b0000_0100) != 0) buttons |= ControllerButton.LeftShoulder;  // L1
        if ((b1 & 0b0000_0010) != 0) buttons |= ControllerButton.RightShoulder; // R1
        if ((b1 & 0b0000_0001) != 0) buttons |= ControllerButton.LeftThumb;     // L3

        if ((b0 & 0b1000_0000) != 0) buttons |= ControllerButton.RightThumb;    // R3
        if ((b0 & 0b0100_0000) != 0) buttons |= ControllerButton.Back;          // Options
        if ((b0 & 0b0010_0000) != 0) buttons |= ControllerButton.Start;         // Menu
        if ((b0 & 0b0001_0000) != 0) buttons |= ControllerButton.Guide;         // Stadia
        if ((b0 & 0b0000_0010) != 0) buttons |= ControllerButton.Capture;       // Capture
        if ((b0 & 0b0000_0001) != 0) buttons |= ControllerButton.Assistant;     // Assistant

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
            case 8: break;
            default: return ControllerState.Neutral;
        }

        // Stadia axis normalization (0x80 neutral, 0x00..0x7F adjusted by -1 per StadiEm/stadia.rs)
        var lx = NormalizeStickAxis(data[4], invertY: false);
        var ly = NormalizeStickAxis(data[5], invertY: true);
        var rx = NormalizeStickAxis(data[6], invertY: false);
        var ry = NormalizeStickAxis(data[7], invertY: true);

        var lt = data[8] / 255f;
        var rt = data[9] / 255f;

        var capabilities = new ControllerCapabilities(
            HasAnalogTriggers: true,
            HasRumble: report.Transport == ConnectionTransport.Usb,
            HasLightbar: false,
            HasTouchpad: false,
            HasMotionSensors: false,
            HasBatteryTelemetry: false,
            HasAssistantAndCaptureButtons: true);

        return new ControllerState(
            ControllerType.Stadia,
            report.Transport,
            IsConnected: true,
            buttons,
            lx,
            ly,
            rx,
            ry,
            lt,
            rt,
            BatteryPercentage: null,
            IsCharging: false,
            report.ReceivedUtc,
            Motion: null,
            Touchpad: null,
            Capabilities: capabilities);
    }

    private static float NormalizeStickAxis(byte raw, bool invertY)
    {
        var adjusted = raw <= 0x7F && raw > 0x00 ? raw - 1 : raw;
        var scaled16 = (adjusted << 8) | ((adjusted << 1) & 0b1111);
        if (scaled16 == 0xFFFE)
        {
            scaled16 = 0xFFFF;
        }

        var centered = invertY
            ? -scaled16 + 0x7FFF
            : scaled16 - 0x8000;

        if (invertY && centered == -1)
        {
            centered = 0;
        }

        var normalized = centered >= 0
            ? centered / 32767f
            : centered / 32768f;

        return Math.Clamp(normalized, -1f, 1f);
    }
}
