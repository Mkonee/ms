using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Hid;

namespace StadiaController.Input.Discovery;

public sealed class HidControllerDeviceDiscovery : IControllerDeviceDiscovery
{
    public const ushort GoogleVendorId = 0x18D1;
    public const ushort StadiaProductId = 0x9400;

    public const ushort SonyVendorId = 0x054C;
    public const ushort DualShock4V1ProductId = 0x05C4;
    public const ushort DualShock4V2ProductId = 0x09CC;
    public const ushort DualShock4WirelessAdapterProductId = 0x0BA0;

    private const ushort GenericDesktopUsagePage = 0x01;
    private const ushort JoystickUsage = 0x04;
    private const ushort GamepadUsage = 0x05;

    public Task<IReadOnlyList<ControllerDeviceInfo>> DiscoverDevicesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.Run<IReadOnlyList<ControllerDeviceInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var rawDevices = Win32HidEnumerator.EnumeratePresentDevices();
            var results = new List<ControllerDeviceInfo>();

            foreach (var raw in rawDevices)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (IsVirtualOutputDevice(raw))
                {
                    continue;
                }

                var controllerType = ClassifyControllerType(raw.VendorId, raw.ProductId);
                if (controllerType == ControllerType.Unknown)
                {
                    continue;
                }

                // Skip non-gamepad HID collections (e.g. DS4 audio/vendor sub-interfaces)
                if (raw.UsagePage != 0 &&
                    (raw.UsagePage != GenericDesktopUsagePage ||
                     (raw.Usage != JoystickUsage && raw.Usage != GamepadUsage)))
                {
                    continue;
                }

                var transport = DetectTransport(raw, controllerType);
                var deviceId = BuildStableDeviceId(raw);

                results.Add(new ControllerDeviceInfo(
                    DeviceId: deviceId,
                    DevicePath: raw.DevicePath,
                    InstanceId: raw.InstanceId,
                    VendorId: raw.VendorId,
                    ProductId: raw.ProductId,
                    ProductName: string.IsNullOrWhiteSpace(raw.ProductName)
                        ? DefaultProductName(controllerType, transport)
                        : raw.ProductName,
                    SerialNumber: raw.SerialNumber,
                    ControllerType: controllerType,
                    Transport: transport,
                    InputReportByteLength: raw.InputReportByteLength,
                    OutputReportByteLength: raw.OutputReportByteLength,
                    IsVirtualDevice: false,
                    IsHiddenByHidHide: false));
            }

            // Deterministic ordering: USB before Bluetooth, Stadia/DS4 consistently ordered by DeviceId
            return results
                .OrderBy(d => d.Transport == ConnectionTransport.Usb ? 0 : 1)
                .ThenBy(d => d.ControllerType)
                .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, cancellationToken);
    }

    internal static ControllerType ClassifyControllerType(ushort vid, ushort pid)
    {
        if (vid == GoogleVendorId && pid == StadiaProductId)
        {
            return ControllerType.Stadia;
        }

        if (vid == SonyVendorId &&
            (pid == DualShock4V1ProductId ||
             pid == DualShock4V2ProductId ||
             pid == DualShock4WirelessAdapterProductId))
        {
            return ControllerType.DualShock4;
        }

        return ControllerType.Unknown;
    }

    internal static bool IsVirtualOutputDevice(HidEnumeratedDevice device)
    {
        // Never treat ViGEm virtual Xbox 360 or ViGEm virtual DS4 or XInput virtual nodes as physical inputs
        if (device.VendorId == 0x045E && (device.ProductId == 0x028E || device.ProductId == 0x02A1))
        {
            return true;
        }

        var combined = $"{device.InstanceId}|{device.HardwareId}|{device.DevicePath}|{device.EnumeratorName}";
        if (combined.Contains("VIGEM", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("IG_", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("XUSB", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    internal static ConnectionTransport DetectTransport(HidEnumeratedDevice device, ControllerType controllerType)
    {
        var combined = $"{device.EnumeratorName}|{device.InstanceId}|{device.HardwareId}|{device.DevicePath}";

        if (combined.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("BTHLEDEVICE", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("00001124-", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("00001812-", StringComparison.OrdinalIgnoreCase))
        {
            return ConnectionTransport.Bluetooth;
        }

        // DualShock 4 Bluetooth reports are >= 78 bytes, while USB reports are 64 bytes
        if (controllerType == ControllerType.DualShock4 && device.InputReportByteLength >= 78)
        {
            return ConnectionTransport.Bluetooth;
        }

        if (combined.Contains("USB", StringComparison.OrdinalIgnoreCase) ||
            device.ProductId == DualShock4WirelessAdapterProductId ||
            device.InputReportByteLength is 64 or 10 or 11)
        {
            return ConnectionTransport.Usb;
        }

        return ConnectionTransport.Unknown;
    }

    private static string BuildStableDeviceId(HidEnumeratedDevice raw)
    {
        if (!string.IsNullOrWhiteSpace(raw.InstanceId))
        {
            return raw.InstanceId;
        }

        return $"HID\\VID_{raw.VendorId:X4}&PID_{raw.ProductId:X4}\\{raw.DevicePath}";
    }

    private static string DefaultProductName(ControllerType type, ConnectionTransport transport) =>
        (type, transport) switch
        {
            (ControllerType.Stadia, ConnectionTransport.Bluetooth) => "Google Stadia Controller (Bluetooth)",
            (ControllerType.Stadia, _) => "Google Stadia Controller (USB)",
            (ControllerType.DualShock4, ConnectionTransport.Bluetooth) => "Sony DualShock 4 (Bluetooth)",
            (ControllerType.DualShock4, _) => "Sony DualShock 4 (USB)",
            _ => "Unknown Controller"
        };
}
