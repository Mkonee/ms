namespace StadiaController.Core.Enums;

public enum ControllerType
{
    Unknown = 0,
    Stadia = 1,
    DualShock4 = 2
}

public enum ConnectionTransport
{
    Unknown = 0,
    Usb = 1,
    Bluetooth = 2
}

public enum VirtualControllerType
{
    Xbox360 = 0,
    DualShock4 = 1
}

public enum InputSelectionMode
{
    AutoDetect = 0,
    StadiaOnly = 1,
    DualShock4Only = 2,
    Manual = 3
}

[Flags]
public enum ControllerButton : uint
{
    None = 0,
    South = 1u << 0,          // A / Cross
    East = 1u << 1,           // B / Circle
    West = 1u << 2,           // X / Square
    North = 1u << 3,          // Y / Triangle
    LeftShoulder = 1u << 4,   // LB / L1
    RightShoulder = 1u << 5,  // RB / R1
    LeftThumb = 1u << 6,      // LS / L3
    RightThumb = 1u << 7,     // RS / R3
    Back = 1u << 8,           // View / Options-Back / Share
    Start = 1u << 9,          // Menu / Options
    Guide = 1u << 10,         // Xbox / Stadia / PS
    DpadUp = 1u << 11,
    DpadDown = 1u << 12,
    DpadLeft = 1u << 13,
    DpadRight = 1u << 14,
    Assistant = 1u << 15,     // Stadia Assistant
    Capture = 1u << 16,       // Stadia Capture / DS4 Share
    TouchpadClick = 1u << 17  // DS4 Touchpad Click
}

public enum DeadZoneShape
{
    Radial = 0,
    Axial = 1
}

public enum ResponseCurveType
{
    Linear = 0,
    Quadratic = 1,
    Cubic = 2,
    SCurve = 3
}

public enum SpecialActionType
{
    None = 0,
    LaunchCommand = 1,
    SwitchProfile = 2,
    ToggleVirtualOutput = 3
}

public enum DriverAvailabilityState
{
    Unknown = 0,
    Available = 1,
    NotInstalled = 2,
    VersionMismatch = 3,
    AccessDenied = 4,
    Error = 5
}

public enum HidHideAvailabilityState
{
    Unknown = 0,
    NotInstalled = 1,
    Available = 2,
    Active = 3,
    Error = 4
}
