using StadiaController.Core.Enums;

namespace StadiaController.Core.Models;

public sealed record ControllerDeviceInfo(
    string DeviceId,
    string DevicePath,
    string InstanceId,
    ushort VendorId,
    ushort ProductId,
    string ProductName,
    string? SerialNumber,
    ControllerType ControllerType,
    ConnectionTransport Transport,
    ushort InputReportByteLength,
    ushort OutputReportByteLength,
    bool IsVirtualDevice = false,
    bool IsHiddenByHidHide = false);

public sealed record RawControllerReport(
    ControllerType ControllerType,
    ConnectionTransport Transport,
    ReadOnlyMemory<byte> Payload,
    DateTimeOffset ReceivedUtc);

public readonly record struct MotionSample(
    float GyroX,
    float GyroY,
    float GyroZ,
    float AccelX,
    float AccelY,
    float AccelZ);

public readonly record struct TouchpadPoint(
    bool IsActive,
    byte TrackingId,
    ushort X,
    ushort Y);

public readonly record struct TouchpadSample(
    TouchpadPoint Finger1,
    TouchpadPoint Finger2,
    bool IsClicked);

public readonly record struct ControllerCapabilities(
    bool HasAnalogTriggers,
    bool HasRumble,
    bool HasLightbar,
    bool HasTouchpad,
    bool HasMotionSensors,
    bool HasBatteryTelemetry,
    bool HasAssistantAndCaptureButtons);

public sealed record ControllerState(
    ControllerType ControllerType,
    ConnectionTransport Transport,
    bool IsConnected,
    ControllerButton Buttons,
    float LeftStickX,
    float LeftStickY,
    float RightStickX,
    float RightStickY,
    float LeftTrigger,
    float RightTrigger,
    byte? BatteryPercentage,
    bool IsCharging,
    DateTimeOffset TimestampUtc,
    MotionSample? Motion = null,
    TouchpadSample? Touchpad = null,
    ControllerCapabilities Capabilities = default)
{
    public static ControllerState Neutral { get; } = new(
        ControllerType.Unknown,
        ConnectionTransport.Unknown,
        IsConnected: false,
        ControllerButton.None,
        LeftStickX: 0f,
        LeftStickY: 0f,
        RightStickX: 0f,
        RightStickY: 0f,
        LeftTrigger: 0f,
        RightTrigger: 0f,
        BatteryPercentage: null,
        IsCharging: false,
        DateTimeOffset.UnixEpoch,
        Motion: null,
        Touchpad: null,
        Capabilities: default);
}

public sealed record RumbleState(
    byte LargeMotor,
    byte SmallMotor,
    byte? LightbarRed = null,
    byte? LightbarGreen = null,
    byte? LightbarBlue = null)
{
    public static RumbleState Off { get; } = new(0, 0);
}

public sealed record TriggeredSpecialAction(
    ControllerButton SourceButton,
    bool IsPressedEvent,
    SpecialActionType ActionType,
    string Argument,
    string? Shell);

public sealed record MappedControllerOutput(
    VirtualControllerType TargetType,
    bool IsActive,
    ControllerButton Buttons,
    float LeftStickX,
    float LeftStickY,
    float RightStickX,
    float RightStickY,
    float LeftTrigger,
    float RightTrigger,
    IReadOnlyList<TriggeredSpecialAction> TriggeredActions,
    TouchpadSample? SourceTouchpad = null,
    MotionSample? SourceMotion = null,
    ControllerCapabilities SourceCapabilities = default)
{
    public static MappedControllerOutput Neutral(VirtualControllerType targetType) => new(
        targetType,
        IsActive: false,
        ControllerButton.None,
        LeftStickX: 0f,
        LeftStickY: 0f,
        RightStickX: 0f,
        RightStickY: 0f,
        LeftTrigger: 0f,
        RightTrigger: 0f,
        Array.Empty<TriggeredSpecialAction>());
}

public sealed record VirtualOutputCapabilities(
    VirtualControllerType TargetType,
    bool SupportsRumble,
    bool SupportsLightbar,
    bool SupportsTouchpadInput,
    bool SupportsMotionInput,
    string CapabilityNotes);
