using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Input.Stadia;

/// <summary>
/// Parses Google Stadia Controller HID input reports (Report ID 0x03, 10 bytes).
/// Applies to USB (VID 0x18D1, PID 0x9400) and Bluetooth LE HID mode on devices
/// already running unlocked Bluetooth firmware (note: Google's official Stadia
/// Bluetooth conversion tool ended Dec 31, 2024; this application does not flash firmware).
/// </summary>
public sealed class StadiaReportParser : IControllerReportParser
{
    public const byte InputReportId = 0x03;
    public const int MinimumReportLength = 10;

    public ControllerType SupportedType => ControllerType.Stadia;

    public bool CanParse(ConnectionTransport transport, ReadOnlySpan<byte> payload)
    {
        var data = TrimOptionalLeadingZero(payload);
        return data.Length >= MinimumReportLength && data[0] == InputReportId && data[1] <= 8;
    }

    public bool TryParse(
        ConnectionTransport transport,
        ReadOnlySpan<byte> payload,
        DateTimeOffset receivedUtc,
        out RawControllerReport? report)
    {
        var data = TrimOptionalLeadingZero(payload);
        if (data.Length < MinimumReportLength || data[0] != InputReportId || data[1] > 8)
        {
            report = null;
            return false;
        }

        report = new RawControllerReport(
            ControllerType.Stadia,
            transport,
            data[..MinimumReportLength].ToArray(),
            receivedUtc);
        return true;
    }

    private static ReadOnlySpan<byte> TrimOptionalLeadingZero(ReadOnlySpan<byte> payload)
    {
        if (payload.Length > 0 && payload[0] == 0x00)
        {
            return payload[1..];
        }

        return payload;
    }
}
