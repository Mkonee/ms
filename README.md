# Stadia Controller Advanced

A Windows 11 x64 desktop application built with **.NET 10**, **C# 13**, **WPF**, **MVVM** (`CommunityToolkit.Mvvm`), Dependency Injection (`Microsoft.Extensions.Hosting`), and **xUnit** for using a **Google Stadia Controller** or **Sony DualShock 4** (USB or Bluetooth) as a virtual **Xbox 360** or **DualShock 4** controller.

## Project Structure
- `src/StadiaController.Core` — Domain models, normalized `ControllerState`, button flags, profile schema (`schemaVersion: 1`), and service/backend contracts.
- `src/StadiaController.Mapping` — `MappingEngine`, `MappingValidator`, `StickProcessor`, and `TriggerProcessor`.
- `src/StadiaController.Infrastructure` — Win32 SetupAPI/HID overlapped I/O, `ViGEmClient.dll` P/Invoke, atomic JSON storage, and bounded rotating file logging.
- `src/StadiaController.Input` — HID device discovery, Stadia USB/Bluetooth provider & parser, DualShock 4 USB/Bluetooth providers & parsers, and state normalizers.
- `src/StadiaController.Output` — `IVirtualControllerBackend`, `ViGEmBackend`, `VirtualControllerManager`, and XUSB/DS4 report translators.
- `src/StadiaController.Services` — `ControllerManager`, `InputSelectionService`, `ProfileManager`, `ApplicationSettingsService`, `DriverManager`, `HidHideService`, `DiagnosticsService`.
- `src/StadiaController.App` — Modern dark WPF MVVM desktop UI (Dashboard, Controller Tester, Mapping, Profiles, Settings, Driver Manager, Diagnostics).
- `tests/StadiaController.Tests` — xUnit unit & integration tests using synthetic fixtures and mock backends.
- `scripts/` — PowerShell automation (`Check-Environment.ps1`, `Build.ps1`, `Test.ps1`, `Run.ps1`, `Check-Driver.ps1`, `Publish.ps1`).
- `profiles/` — Starter `Default-Xbox360.json` and `Default-DualShock4.json` profiles.
- `docs/` — `LEGACY-ANALYSIS.md`, `ARCHITECTURE.md`, `TEST-PLAN.md`, `BLUETOOTH.md`, `DRIVER-GUIDE.md`, `CONTROLLER-SUPPORT.md`.

## Quick Start (Windows 11 x64)
1. Install **.NET 10 SDK (x64)**.
2. Verify environment and drivers:
   ```powershell
   .\scripts\Check-Environment.ps1
   .\scripts\Check-Driver.ps1
   ```
3. Build and run automated unit tests:
   ```powershell
   .\scripts\Build.ps1 -Configuration Release
   .\scripts\Test.ps1 -Configuration Release
   ```
4. Launch the WPF application:
   ```powershell
   .\scripts\Run.ps1
   ```

> **Note**: This workspace also retains the Node.js/React web preview entrypoint (`package.json`, `server.ts`, `src/*.ts(x)`) for the AI Studio Linux runtime; the `.NET 10` WPF solution (`StadiaControllerAdvanced.sln`) must be compiled and executed on Windows 11 x64.
