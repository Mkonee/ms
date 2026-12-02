using System.Runtime.InteropServices;

namespace StadiaController.Infrastructure.Native;

public enum VigemError : uint
{
    None = 0x20000000,
    BusNotFound = 0xE0000001,
    NoFreeSlot = 0xE0000002,
    InvalidTarget = 0xE0000003,
    RemovalFailed = 0xE0000004,
    AlreadyConnected = 0xE0000005,
    TargetUninitialized = 0xE0000006,
    TargetNotPluggedIn = 0xE0000007,
    BusVersionMismatch = 0xE0000008,
    BusAccessFailed = 0xE0000009,
    CallbackAlreadyRegistered = 0xE0000010,
    CallbackNotFound = 0xE0000011,
    BusAlreadyConnected = 0xE0000012,
    BusInvalidHandle = 0xE0000013,
    XusbUserIndexOutOfRange = 0xE0000014,
    InvalidParameter = 0xE0000015,
    NotSupported = 0xE0000016
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct XusbReportNative
{
    public ushort wButtons;
    public byte bLeftTrigger;
    public byte bRightTrigger;
    public short sThumbLX;
    public short sThumbLY;
    public short sThumbRX;
    public short sThumbRY;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ds4ReportNative
{
    public byte bThumbLX;
    public byte bThumbLY;
    public byte bThumbRX;
    public byte bThumbRY;
    public ushort wButtons;
    public byte bSpecial;
    public byte bTriggerL;
    public byte bTriggerR;
}

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ds4LightbarColorNative
{
    public byte Red;
    public byte Green;
    public byte Blue;
}

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
public delegate void VigemX360NotificationCallback(
    nint client,
    nint target,
    byte largeMotor,
    byte smallMotor,
    byte ledNumber,
    nint userData);

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
public delegate void VigemDs4NotificationCallback(
    nint client,
    nint target,
    byte largeMotor,
    byte smallMotor,
    Ds4LightbarColorNative lightbarColor,
    nint userData);

public static class ViGEmNative
{
    private const string DllName = "ViGEmClient.dll";

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern nint vigem_alloc();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void vigem_free(nint vigem);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_connect(nint vigem);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void vigem_disconnect(nint vigem);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern nint vigem_target_x360_alloc();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern nint vigem_target_ds4_alloc();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void vigem_target_free(nint target);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_add(nint vigem, nint target);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_remove(nint vigem, nint target);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool vigem_target_is_attached(nint target);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_x360_update(nint vigem, nint target, XusbReportNative report);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_ds4_update(nint vigem, nint target, Ds4ReportNative report);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_x360_register_notification(
        nint vigem,
        nint target,
        VigemX360NotificationCallback notification,
        nint userData);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void vigem_target_x360_unregister_notification(nint target);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern VigemError vigem_target_ds4_register_notification(
        nint vigem,
        nint target,
        VigemDs4NotificationCallback notification,
        nint userData);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void vigem_target_ds4_unregister_notification(nint target);
}
