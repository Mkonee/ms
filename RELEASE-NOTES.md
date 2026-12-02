# Stadia Controller Advanced v1.0.0

A Windows 11 x64 desktop application built with **.NET 10**, **C# 13**, **WPF**, **MVVM** (`CommunityToolkit.Mvvm`), Dependency Injection (`Microsoft.Extensions.Hosting`), and **xUnit**.

## Highlights
- **Single-Input Physical Support**: Google Stadia Controller (USB & Bluetooth LE HID where already flashed with Google Bluetooth firmware) and Sony DualShock 4 (USB & Bluetooth Classic with transport-specific HID parsers).
- **Runtime Virtual Output Switching**: Switch between a virtual **Xbox 360** or **DualShock 4** controller without rebuilding, backed by `IVirtualControllerBackend` (`ViGEmBackend`) with strict teardown-and-neutralization sequencing.
- **Mapping & Profiles**: Remap buttons and D-pad, tune radial/axial dead-zones, sensitivity, response curves, axis inversion, hair-triggers, and manage/import/export schema-versioned JSON profiles (`Default-Xbox360.json`, `Default-DualShock4.json`).
- **7-Page Dark Desktop UI**: Dashboard, Controller Tester (distinct Stadia vs. DualShock 4 views and explicit `Not available` states for missing sensors), Mapping, Profiles, Settings, Driver Manager & HidHide, and Diagnostics (with JSON export and bounded rotating logs).
- **Opt-In HidHide & Safe Driver Diagnostics**: Inspects `ViGEmBus` / `ViGEmClient.dll` and `HidHide` availability without silently installing kernel drivers, modifying Windows driver signature enforcement, or auto-hiding devices.

## Important Notes Before Running
- **Virtual Controller Driver (`ViGEmBus` + `ViGEmClient.dll`)**: `ViGEmBus` is an archived/legacy driver and is **not** installed automatically by this app. Install `ViGEmBus` manually and ensure x64 `ViGEmClient.dll` is on `PATH` or placed next to `StadiaController.App.exe`. Without `ViGEmBus`, the app launches cleanly into diagnostic/physical-tester mode.
- **Stadia Bluetooth Firmware**: Google's official Stadia Bluetooth conversion tool ended on December 31, 2024. This application does not flash or convert controller firmware; Bluetooth wireless input works only on Stadia controllers already running Bluetooth LE firmware.
- **Sensor Capabilities**: Controls absent from physical hardware (such as gyro/accelerometer/touchpad on the Stadia controller, or battery/motion on basic DualShock 4 Bluetooth `0x01` reports) remain neutral / `Not available` rather than fabricated.
- **Test Coverage**: Automated CI `xUnit` tests validate mapping, normalization, parsers, backend switching, and service guardrails using synthetic fixtures. Physical USB/Bluetooth controller and `joy.cpl` checks are covered by the manual verification checklist in `docs/TEST-PLAN.md`.

## Release Downloads & Checksum Verification
- `StadiaControllerAdvanced-v1.0.0-win-x64-selfcontained.zip` — Includes the self-contained single-file `.exe`, `profiles/`, `README.md`, and `LICENSE` (no separate .NET 10 Desktop Runtime required).
- `StadiaControllerAdvanced-v1.0.0-win-x64-framework-dependent.zip` — Smaller package requiring the **.NET 10 Windows Desktop Runtime (x64)**.
- `StadiaControllerAdvanced-v1.0.0-win-x64.exe` — Standalone single-file executable.
- `SHA256SUMS.txt` — SHA-256 verification hashes for all release files.

Verify a downloaded file in PowerShell:
```powershell
Get-FileHash .\StadiaControllerAdvanced-v1.0.0-win-x64-selfcontained.zip -Algorithm SHA256
```
