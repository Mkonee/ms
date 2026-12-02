using System.Runtime.InteropServices;
using System.Text;
using StadiaController.Infrastructure.Native;

namespace StadiaController.Infrastructure.Hid;

public sealed record HidEnumeratedDevice(
    string DevicePath,
    string InstanceId,
    string HardwareId,
    string EnumeratorName,
    ushort VendorId,
    ushort ProductId,
    ushort VersionNumber,
    string ProductName,
    string? SerialNumber,
    ushort UsagePage,
    ushort Usage,
    ushort InputReportByteLength,
    ushort OutputReportByteLength);

public static class Win32HidEnumerator
{
    public static IReadOnlyList<HidEnumeratedDevice> EnumeratePresentDevices()
    {
        var results = new List<HidEnumeratedDevice>();
        HidNativeMethods.HidD_GetHidGuid(out var hidGuid);

        var infoSet = HidNativeMethods.SetupDiGetClassDevsW(
            ref hidGuid,
            enumerator: null,
            hwndParent: nint.Zero,
            HidNativeMethods.DIGCF_PRESENT | HidNativeMethods.DIGCF_DEVICEINTERFACE);

        if (infoSet == nint.Zero || infoSet == new nint(-1))
        {
            return results;
        }

        try
        {
            var interfaceData = new HidNativeMethods.SP_DEVICE_INTERFACE_DATA
            {
                cbSize = (uint)Marshal.SizeOf<HidNativeMethods.SP_DEVICE_INTERFACE_DATA>()
            };

            for (uint index = 0;
                 HidNativeMethods.SetupDiEnumDeviceInterfaces(infoSet, nint.Zero, ref hidGuid, index, ref interfaceData);
                 index++)
            {
                var devInfoData = new HidNativeMethods.SP_DEVINFO_DATA
                {
                    cbSize = (uint)Marshal.SizeOf<HidNativeMethods.SP_DEVINFO_DATA>()
                };

                _ = HidNativeMethods.SetupDiGetDeviceInterfaceDetailW(
                    infoSet,
                    ref interfaceData,
                    nint.Zero,
                    0,
                    out var requiredSize,
                    ref devInfoData);

                if (requiredSize <= 4)
                {
                    continue;
                }

                var detailBuffer = Marshal.AllocHGlobal((int)requiredSize);
                try
                {
                    // On 64-bit Windows, SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize is 8 bytes; on 32-bit, 6 bytes.
                    Marshal.WriteInt32(detailBuffer, nint.Size == 8 ? 8 : 6);

                    if (!HidNativeMethods.SetupDiGetDeviceInterfaceDetailW(
                            infoSet,
                            ref interfaceData,
                            detailBuffer,
                            requiredSize,
                            out _,
                            ref devInfoData))
                    {
                        continue;
                    }

                    var devicePath = Marshal.PtrToStringUni(detailBuffer + 4);
                    if (string.IsNullOrWhiteSpace(devicePath))
                    {
                        continue;
                    }

                    var instanceId = ReadDeviceInstanceId(infoSet, ref devInfoData);
                    var hardwareId = ReadRegistryStringProperty(infoSet, ref devInfoData, HidNativeMethods.SPDRP_HARDWAREID);
                    var enumeratorName = ReadRegistryStringProperty(infoSet, ref devInfoData, HidNativeMethods.SPDRP_ENUMERATOR_NAME);

                    if (TryReadHidMetadata(
                            devicePath,
                            instanceId,
                            hardwareId,
                            enumeratorName,
                            out var deviceInfo))
                    {
                        results.Add(deviceInfo!);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuffer);
                }
            }
        }
        finally
        {
            _ = HidNativeMethods.SetupDiDestroyDeviceInfoList(infoSet);
        }

        return results;
    }

    private static string ReadDeviceInstanceId(nint infoSet, ref HidNativeMethods.SP_DEVINFO_DATA devInfoData)
    {
        var buffer = new char[512];
        if (!HidNativeMethods.SetupDiGetDeviceInstanceIdW(
                infoSet,
                ref devInfoData,
                buffer,
                (uint)buffer.Length,
                out var requiredSize))
        {
            return string.Empty;
        }

        var len = Math.Max(0, (int)requiredSize - 1);
        return new string(buffer, 0, Math.Min(len, buffer.Length)).TrimEnd('\0');
    }

    private static string ReadRegistryStringProperty(
        nint infoSet,
        ref HidNativeMethods.SP_DEVINFO_DATA devInfoData,
        uint property)
    {
        _ = HidNativeMethods.SetupDiGetDeviceRegistryPropertyW(
            infoSet,
            ref devInfoData,
            property,
            out _,
            null,
            0,
            out var requiredSize);

        if (requiredSize == 0 || requiredSize > 8192)
        {
            return string.Empty;
        }

        var buffer = new byte[requiredSize];
        if (!HidNativeMethods.SetupDiGetDeviceRegistryPropertyW(
                infoSet,
                ref devInfoData,
                property,
                out _,
                buffer,
                requiredSize,
                out _))
        {
            return string.Empty;
        }

        var text = Encoding.Unicode.GetString(buffer);
        var nullIndex = text.IndexOf('\0');
        return nullIndex >= 0 ? text[..nullIndex] : text;
    }

    private static bool TryReadHidMetadata(
        string devicePath,
        string instanceId,
        string hardwareId,
        string enumeratorName,
        out HidEnumeratedDevice? info)
    {
        info = null;

        using var handle = HidNativeMethods.CreateFileW(
            devicePath,
            desiredAccess: 0, // Metadata-only query without claiming read/write access
            HidNativeMethods.FILE_SHARE_READ | HidNativeMethods.FILE_SHARE_WRITE,
            nint.Zero,
            HidNativeMethods.OPEN_EXISTING,
            0,
            nint.Zero);

        if (handle.IsInvalid)
        {
            return false;
        }

        var attrs = new HidNativeMethods.HIDD_ATTRIBUTES
        {
            Size = (uint)Marshal.SizeOf<HidNativeMethods.HIDD_ATTRIBUTES>()
        };

        if (!HidNativeMethods.HidD_GetAttributes(handle, ref attrs))
        {
            return false;
        }

        var productName = ReadHidString(handle, HidNativeMethods.HidD_GetProductString) ?? string.Empty;
        var serialNumber = ReadHidString(handle, HidNativeMethods.HidD_GetSerialNumberString);

        ushort usagePage = 0;
        ushort usage = 0;
        ushort inputLen = 0;
        ushort outputLen = 0;

        if (HidNativeMethods.HidD_GetPreparsedData(handle, out var preparsed) && preparsed != nint.Zero)
        {
            try
            {
                if (HidNativeMethods.HidP_GetCaps(preparsed, out var caps) == HidNativeMethods.HIDP_STATUS_SUCCESS)
                {
                    usagePage = caps.UsagePage;
                    usage = caps.Usage;
                    inputLen = caps.InputReportByteLength;
                    outputLen = caps.OutputReportByteLength;
                }
            }
            finally
            {
                _ = HidNativeMethods.HidD_FreePreparsedData(preparsed);
            }
        }

        info = new HidEnumeratedDevice(
            devicePath,
            instanceId,
            hardwareId,
            enumeratorName,
            attrs.VendorID,
            attrs.ProductID,
            attrs.VersionNumber,
            productName,
            string.IsNullOrWhiteSpace(serialNumber) ? null : serialNumber,
            usagePage,
            usage,
            inputLen,
            outputLen);

        return true;
    }

    private static string? ReadHidString(
        Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        Func<Microsoft.Win32.SafeHandles.SafeFileHandle, byte[], uint, bool> getter)
    {
        var buffer = new byte[512];
        if (!getter(handle, buffer, (uint)buffer.Length))
        {
            return null;
        }

        var decoded = Encoding.Unicode.GetString(buffer);
        var nullIdx = decoded.IndexOf('\0');
        var trimmed = (nullIdx >= 0 ? decoded[..nullIdx] : decoded).Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
