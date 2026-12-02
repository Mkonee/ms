using CommunityToolkit.Mvvm.ComponentModel;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public sealed partial class ControllerTesterViewModel : ObservableObject
{
    private readonly IControllerManager _controllerManager;
    private readonly IVirtualControllerManager _virtualControllerManager;

    public ControllerTesterViewModel(
        IControllerManager controllerManager,
        IVirtualControllerManager virtualControllerManager)
    {
        _controllerManager = controllerManager;
        _virtualControllerManager = virtualControllerManager;
    }

    [ObservableProperty] private bool _isDisconnectedEmptyState = true;
    [ObservableProperty] private bool _isStadiaLayout;
    [ObservableProperty] private bool _isDualShock4Layout;
    [ObservableProperty] private string _controllerHeader = "No Physical Controller Connected";
    [ObservableProperty] private string _transportLabel = "Connect a Google Stadia or Sony DualShock 4 controller via USB or Bluetooth.";

    // Physical Input Telemetry
    [ObservableProperty] private float _leftStickX;
    [ObservableProperty] private float _leftStickY;
    [ObservableProperty] private float _rightStickX;
    [ObservableProperty] private float _rightStickY;
    [ObservableProperty] private float _leftTrigger;
    [ObservableProperty] private float _rightTrigger;

    [ObservableProperty] private bool _btnSouth;
    [ObservableProperty] private bool _btnEast;
    [ObservableProperty] private bool _btnWest;
    [ObservableProperty] private bool _btnNorth;
    [ObservableProperty] private bool _btnLb;
    [ObservableProperty] private bool _btnRb;
    [ObservableProperty] private bool _btnL3;
    [ObservableProperty] private bool _btnR3;
    [ObservableProperty] private bool _btnBack;
    [ObservableProperty] private bool _btnStart;
    [ObservableProperty] private bool _btnGuide;
    [ObservableProperty] private bool _btnAssistant;
    [ObservableProperty] private bool _btnCapture;
    [ObservableProperty] private bool _btnTouchpadClick;
    [ObservableProperty] private bool _dpadUp;
    [ObservableProperty] private bool _dpadDown;
    [ObservableProperty] private bool _dpadLeft;
    [ObservableProperty] private bool _dpadRight;

    [ObservableProperty] private string _batteryText = "Not available";
    [ObservableProperty] private string _motionText = "Not available";
    [ObservableProperty] private string _touchpadText = "Not available";

    // Virtual Output Telemetry
    [ObservableProperty] private string _virtualTargetLabel = "Xbox360 (Disconnected)";
    [ObservableProperty] private float _virtualLeftStickX;
    [ObservableProperty] private float _virtualLeftStickY;
    [ObservableProperty] private float _virtualRightStickX;
    [ObservableProperty] private float _virtualRightStickY;
    [ObservableProperty] private float _virtualLeftTrigger;
    [ObservableProperty] private float _virtualRightTrigger;
    [ObservableProperty] private string _virtualButtonsText = "None";
    [ObservableProperty] private string _capabilityNotes = "—";

    public void RefreshSnapshot()
    {
        var input = _controllerManager.CurrentInputState;
        var output = _controllerManager.CurrentOutputState;
        var device = _controllerManager.ActiveDevice;

        if (!input.IsConnected || device is null)
        {
            IsDisconnectedEmptyState = true;
            IsStadiaLayout = false;
            IsDualShock4Layout = false;
            ControllerHeader = "No Physical Controller Connected";
            TransportLabel = "Connect a Google Stadia or Sony DualShock 4 controller via USB or Bluetooth.";
            ResetPhysicalTelemetry();
        }
        else
        {
            IsDisconnectedEmptyState = false;
            IsStadiaLayout = input.ControllerType == ControllerType.Stadia;
            IsDualShock4Layout = input.ControllerType == ControllerType.DualShock4;
            ControllerHeader = device.ProductName;
            TransportLabel = $"{input.ControllerType} via {input.Transport} (VID 0x{device.VendorId:X4} PID 0x{device.ProductId:X4})";

            LeftStickX = input.LeftStickX;
            LeftStickY = input.LeftStickY;
            RightStickX = input.RightStickX;
            RightStickY = input.RightStickY;
            LeftTrigger = input.LeftTrigger;
            RightTrigger = input.RightTrigger;

            var b = input.Buttons;
            BtnSouth = b.HasFlag(ControllerButton.South);
            BtnEast = b.HasFlag(ControllerButton.East);
            BtnWest = b.HasFlag(ControllerButton.West);
            BtnNorth = b.HasFlag(ControllerButton.North);
            BtnLb = b.HasFlag(ControllerButton.LeftShoulder);
            BtnRb = b.HasFlag(ControllerButton.RightShoulder);
            BtnL3 = b.HasFlag(ControllerButton.LeftThumb);
            BtnR3 = b.HasFlag(ControllerButton.RightThumb);
            BtnBack = b.HasFlag(ControllerButton.Back);
            BtnStart = b.HasFlag(ControllerButton.Start);
            BtnGuide = b.HasFlag(ControllerButton.Guide);
            BtnAssistant = b.HasFlag(ControllerButton.Assistant);
            BtnCapture = b.HasFlag(ControllerButton.Capture);
            BtnTouchpadClick = b.HasFlag(ControllerButton.TouchpadClick);
            DpadUp = b.HasFlag(ControllerButton.DpadUp);
            DpadDown = b.HasFlag(ControllerButton.DpadDown);
            DpadLeft = b.HasFlag(ControllerButton.DpadLeft);
            DpadRight = b.HasFlag(ControllerButton.DpadRight);

            BatteryText = input.Capabilities.HasBatteryTelemetry && input.BatteryPercentage.HasValue
                ? $"{input.BatteryPercentage}% {(input.IsCharging ? "(Charging)" : "(Discharging)")}"
                : "Not available";

            MotionText = input.Capabilities.HasMotionSensors && input.Motion is { } m
                ? $"Gyro ({m.GyroX:F2}, {m.GyroY:F2}, {m.GyroZ:F2}) | Accel ({m.AccelX:F2}, {m.AccelY:F2}, {m.AccelZ:F2})"
                : "Not available";

            TouchpadText = input.Capabilities.HasTouchpad && input.Touchpad is { } tp
                ? $"F1: {(tp.Finger1.IsActive ? $"({tp.Finger1.X},{tp.Finger1.Y})" : "Up")} | F2: {(tp.Finger2.IsActive ? $"({tp.Finger2.X},{tp.Finger2.Y})" : "Up")} | Click: {tp.IsClicked}"
                : "Not available";
        }

        var vConnected = _virtualControllerManager.IsTargetConnected;
        VirtualTargetLabel = $"{_virtualControllerManager.SelectedOutputType} ({(vConnected ? "Connected" : "Disconnected")})";
        VirtualLeftStickX = output.LeftStickX;
        VirtualLeftStickY = output.LeftStickY;
        VirtualRightStickX = output.RightStickX;
        VirtualRightStickY = output.RightStickY;
        VirtualLeftTrigger = output.LeftTrigger;
        VirtualRightTrigger = output.RightTrigger;
        VirtualButtonsText = output.Buttons == ControllerButton.None ? "None" : output.Buttons.ToString();
        CapabilityNotes = _virtualControllerManager
            .GetCurrentCapabilities(input.Capabilities)
            .CapabilityNotes;
    }

    private void ResetPhysicalTelemetry()
    {
        LeftStickX = 0f;
        LeftStickY = 0f;
        RightStickX = 0f;
        RightStickY = 0f;
        LeftTrigger = 0f;
        RightTrigger = 0f;
        BtnSouth = BtnEast = BtnWest = BtnNorth = false;
        BtnLb = BtnRb = BtnL3 = BtnR3 = false;
        BtnBack = BtnStart = BtnGuide = false;
        BtnAssistant = BtnCapture = BtnTouchpadClick = false;
        DpadUp = DpadDown = DpadLeft = DpadRight = false;
        BatteryText = "Not available";
        MotionText = "Not available";
        TouchpadText = "Not available";
    }
}
