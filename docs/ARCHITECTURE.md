# Stadia Controller Advanced — System Architecture

## 1. Architectural Principles
- **Target Runtime**: .NET 10 (`net10.0` for platform-neutral libraries, `net10.0-windows` for Windows/WPF layers), C# 13, Windows 11 x64.
- **Strict Layer Separation**: UI (`App`) never calls Win32 HID, ViGEm, or HidHide APIs directly. `Core` has zero dependencies on WPF, Win32, or third-party driver SDKs.
- **Single Active Input & Single Active Output**: Exactly one physical input controller (`Stadia` or `DualShock4`) and one virtual output target (`Xbox360` or `DualShock4`) may be active at a time.
- **Fail-Safe Neutral State**: Disconnecting a physical controller, switching input devices, switching output targets, or canceling the pipeline immediately emits `ControllerState.Neutral` so stuck inputs never occur.
- **Non-Invasive Driver & HidHide Policy**: Never silently install drivers, never alter Windows driver signature enforcement, and never auto-hide devices in HidHide without explicit user consent.

---

## 2. Solution & Project Layer Responsibilities

| Project | Target Framework | Responsibility |
|---|---|---|
| `StadiaController.Core` | `net10.0` | Domain models (`ControllerState`, `ControllerDeviceInfo`, `ControllerProfile`), enums/flags (`ControllerButton`, `ControllerType`, `VirtualControllerType`), all service/provider/backend interfaces. Zero external driver or UI dependencies. |
| `StadiaController.Mapping` | `net10.0` | `MappingEngine`, `MappingValidator`, `StickProcessor` (radial/axial dead-zones, anti-dead-zone, sensitivity, response curves, inversion), `TriggerProcessor`, and profile schema validation. |
| `StadiaController.Input` | `net10.0-windows` | `IControllerDeviceDiscovery`, `IControllerInputProvider` implementations for Google Stadia (USB/BT) and Sony DualShock 4 (USB/BT), `IControllerReportParser`, `IControllerStateNormalizer`, and rumble/lightbar output dispatch. |
| `StadiaController.Output` | `net10.0-windows` | `IVirtualControllerManager` and `IVirtualControllerBackend` implementations starting with `ViGEmBackend`, translating `MappedControllerOutput` into virtual Xbox 360 (`XUSB`) and DualShock 4 (`DS4`) reports and forwarding rumble notifications back to `Input`. |
| `StadiaController.Services` | `net10.0-windows` | Orchestration services: `ControllerManager`, `InputSelectionService`, `ProfileManager` (JSON persistence), `DriverManager` (ViGEmBus detection/diagnostics), `HidHideService` (opt-in device cloaking), `DiagnosticsService`. |
| `StadiaController.Infrastructure` | `net10.0-windows` | Low-level Windows integration: Win32 HID/SetupAPI P/Invoke, `ViGEmClient` native interop, HidHide CLI/IOCTL wrapper, `Microsoft.Extensions.Logging` file/debug providers, atomic JSON file storage. |
| `StadiaController.App` | `net10.0-windows` (`UseWPF`) | WPF UI, XAML views, `CommunityToolkit.Mvvm` ViewModels, DI Host setup (`IHost`), UI-thread `Dispatcher` marshaling with throttled visual updates. |
| `StadiaController.Tests` | `net10.0` | xUnit unit and integration tests for `MappingEngine`, `MappingValidator`, `StickProcessor`, `TriggerProcessor`, parsers, state transitions, and profile serialization. |

---

## 3. End-to-End Data Flow

### 3.1 Input-to-Virtual-Output Pipeline
```text
Physical Controller (USB / Bluetooth HID)
   │
   ▼
[1. Device Discovery] (IControllerDeviceDiscovery)
   │  Enumerates HID paths, VID/PID, transport (USB vs BT), HidHide status
   ▼
[2. Input Provider] (IControllerInputProvider)
   │  Async overlapped/HID read loop on dedicated background task (CancellationToken)
   ▼
[3. Report Parser] (IControllerReportParser)
   │  Validates report ID & length; decodes raw HID bytes into RawControllerReport
   ▼
[4. State Normalizer] (IControllerStateNormalizer)
   │  Produces immutable, hardware-agnostic ControllerState ([-1..1] sticks, [0..1] triggers, ControllerButton flags)
   ▼
[5. Input Selection Service] (IInputSelectionService)
   │  Enforces single active physical controller (Auto-Detect priority or Manual selection)
   │  Emits ControllerState.Neutral on disconnect or source switch
   ▼
[6. Mapping Engine] (IMappingEngine)
   │  Applies active ControllerProfile: button remaps, StickProcessor, TriggerProcessor, special button hooks
   ▼
[7. Virtual Output Manager] (IVirtualControllerManager)
   │  Routes MappedControllerOutput to active virtual target (Xbox 360 OR DualShock 4)
   ▼
[8. Virtual Controller Backend] (IVirtualControllerBackend -> ViGEmBackend)
   │  Submits XUSB / DS4 report to ViGEmBus kernel driver
   ▼
Virtual Xbox 360 / Virtual DualShock 4 (Seen by Windows & Games)
```

### 3.2 Reverse Force-Feedback (Rumble / LED) Pipeline
```text
Game / XInput / DS4 Output
   ▼
ViGEmBackend Notification Callback (native thread)
   ▼
IVirtualControllerManager.RumbleReceived (marshaled onto bounded async channel)
   ▼
IControllerManager -> Active IControllerInputProvider.SetRumbleAsync(RumbleState, ct)
   ▼
Physical Stadia / DualShock 4 HID Output Report
```

---

## 4. Dependency Injection Setup
The WPF `App.xaml.cs` bootstraps `Host.CreateApplicationBuilder()`:
- **Core / Mapping**:
  - `Singleton<IMappingEngine, MappingEngine>()`
  - `Singleton<MappingValidator>()`
- **Input / Output**:
  - `Singleton<IControllerDeviceDiscovery, HidDeviceDiscovery>()`
  - `Singleton<IControllerInputProvider, StadiaInputProvider>()`
  - `Singleton<IControllerInputProvider, DualShock4InputProvider>()`
  - `Singleton<IVirtualControllerBackend, ViGEmBackend>()`
  - `Singleton<IVirtualControllerManager, VirtualControllerManager>()`
- **Services**:
  - `Singleton<IInputSelectionService, InputSelectionService>()`
  - `Singleton<IControllerManager, ControllerManager>()`
  - `Singleton<IProfileManager, ProfileManager>()`
  - `Singleton<IDriverManager, DriverManager>()`
  - `Singleton<IHidHideService, HidHideService>()`
  - `Singleton<IDiagnosticsService, DiagnosticsService>()`
- **UI (WPF)**:
  - `Singleton<MainWindow>()`
  - `Singleton<MainViewModel>()`
  - `Transient<MappingViewModel>()`, `Transient<DiagnosticsViewModel>()`

---

## 5. Threading, Async & Cancellation Model
1. **Zero UI Thread Blocking**:
   - All HID enumeration, device opening, overlapped reading, profile disk I/O, driver queries, and HidHide CLI/IOCTL calls run off the UI thread via `async`/`await` and `CancellationToken`.
2. **Real-Time Input Loop Isolation**:
   - The active `IControllerInputProvider` reads HID packets in a dedicated background loop with a linked `CancellationTokenSource`.
   - High-frequency reports are pushed into a bounded `Channel<ControllerState>` (`Capacity = 1`, `BoundedChannelFullMode.DropOldest`) or processed inline on the pipeline worker so stale frames never queue up under load.
3. **UI Telemetry Throttling**:
   - The UI controller visualizer subscribes to throttled state snapshots (~30–60 Hz) marshaled via `Dispatcher.InvokeAsync` so 250 Hz–1000 Hz controller polling never saturates the WPF render thread.
4. **Native Callback Safety**:
   - ViGEm vibration callbacks execute on a native/driver thread. `ViGEmBackend` keeps the callback lock-free by writing `RumbleState` into a bounded channel (`DropOldest`), which an async worker drains via `IControllerInputProvider.SetRumbleAsync`.
5. **Graceful Shutdown & Device Switch**:
   - On disconnect, profile switch, output type switch, or application exit:
     1. Cancel the active input loop token and await loop completion (with bounded timeout).
     2. Push `MappedControllerOutput.Neutral` to `IVirtualControllerManager`.
     3. Unregister rumble callbacks and unplug/dispose the virtual target cleanly.
