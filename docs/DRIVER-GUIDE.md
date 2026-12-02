# Driver & HidHide Guide

## 1. ViGEmBus (Virtual Controller Driver)
- **Architecture Role**: Virtual Xbox 360 and DualShock 4 emulation is isolated behind `IVirtualControllerBackend` with `ViGEmBackend` as the initial backend.
- **Legacy Status**: `ViGEmBus` is an archived/end-of-life project upstream (`https://github.com/nefarius/ViGEmBus`). **Stadia Controller Advanced** never silently installs kernel drivers and never alters Windows Driver Signature Enforcement or `testsigning`.
- **Setup**:
  1. Download and manually install the official signed `ViGEmBus` release if desired.
  2. Ensure x64 `ViGEmClient.dll` is present in the application output directory (`src\StadiaController.App\bin\...\`) or on Windows `PATH`.
  3. Use the **Driver Manager** page or `scripts\Check-Driver.ps1` to verify the `vigembus` service and probe virtual target creation.

## 2. Optional HidHide (Double-Input Prevention)
- **Why HidHide is Optional**: Without HidHide, games that read raw HID/DirectInput alongside XInput may see both the physical Stadia/DS4 controller and the virtual Xbox 360 controller.
- **Safety Guarantees**:
  - Stadia Controller Advanced **never** auto-hides all devices.
  - Stadia Controller Advanced **never** hides virtual ViGEm devices (`ROOT\`, `VIGEM`, `XUSB`, `VID_045E&PID_028E`).
  - Explicit user consent is required in the **Driver Manager** UI before `HidHideCLI.exe` is invoked.
  - This application automatically registers its own executable path (`--app-reg`) so it can continue reading the cloaked physical controller.
  - Use **Unhide Selected** or **Unhide All (Undo)** at any time to restore visibility.
