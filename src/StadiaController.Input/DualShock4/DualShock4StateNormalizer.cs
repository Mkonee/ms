using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Input.DualShock4;

public sealed class DualShock4StateNormalizer : IControllerStateNormalizer
{
    public ControllerType SupportedType => ControllerType.DualShock4;

    public ControllerState Normalize(RawControllerReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return report.Transport switch
        {
            ConnectionTransport.Usb => DualShock4UsbReportParser.DecodeUsbPayload(report.Payload.Span, report.ReceivedUtc),
            ConnectionTransport.Bluetooth => DualShock4BluetoothReportParser.DecodeBluetoothPayload(report.Payload.Span, report.ReceivedUtc),
            _ => ControllerState.Neutral
        };
    }
}
