# Legacy Archive Analysis (`stadiacontroller.zip`)

## 1. Purpose & Scope
This document records strictly verified metadata from the legacy `stadiacontroller.zip` distribution and defines the exact local Windows 11 inspection commands required before making any assumptions about binary architecture, dependencies, or runtime behavior.

> **Important Boundaries**
> - The legacy archive contains **compiled binaries only** — original source code is **not** included in `stadiacontroller.zip`.
> - The **ViGEmBus** kernel-mode driver (`ViGEmBus.sys`) is **not** included in `stadiacontroller.zip` and must not be assumed to be present on a target machine.
> - Do **not** fabricate HID report byte layouts, driver signatures, or hardware test results without running local inspection and physical device verification.

---

## 2. Verified Facts (From Archive Metadata)

| Artifact | Verified Fact | Notes |
|---|---|---|
| `stadiacontroller.zip` | Legacy distribution archive | Contains two extracted payload files |
| `stadiacontroller.exe` | File size: `5,417,020` bytes (~5.17 MiB) | Main executable binary; compiler/runtime and architecture require PE inspection |
| `ViGEmClient.dll` | File size: `314,880` bytes (~307.5 KiB) | User-mode ViGEm client library; communicates with the separate `ViGEmBus` kernel driver via IOCTLs |

### Architectural Implications of Verified Facts
1. `ViGEmClient.dll` is a user-mode client wrapper (`vigem_alloc`, `vigem_connect`, `vigem_target_x360_alloc`, etc.). It **cannot** emulate controllers by itself; it depends on the separate `ViGEmBus` kernel driver being installed and running on Windows.
2. `ViGEmBus` is officially archived/end-of-life upstream. **Stadia Controller Advanced** treats `ViGEmBackend` as an initial, replaceable implementation behind `IVirtualControllerBackend`, never silently installs kernel drivers, and never modifies Windows driver signature enforcement or test-signing settings.
3. Because `stadiacontroller.exe` is ~5.17 MiB, it may be a statically linked native binary (e.g., Go or Rust) or a self-contained single-file/native-AOT binary, which must be confirmed via PE header and import/string inspection on Windows.

---

## 3. Required Local Windows Inspection Commands

Run the following read-only commands in an elevated or standard PowerShell / Visual Studio Developer Command Prompt against the extracted `stadiacontroller.zip` contents:

### 3.1 File Hashes & Authenticode Signatures
```powershell
Get-FileHash .\stadiacontroller.zip, .\stadiacontroller.exe, .\ViGEmClient.dll -Algorithm SHA256 | Format-Table -AutoSize
Get-AuthenticodeSignature .\stadiacontroller.exe, .\ViGEmClient.dll | Format-List Path, Status, StatusMessage, SignerCertificate
(Get-Item .\stadiacontroller.exe, .\ViGEmClient.dll).VersionInfo | Format-List FileName, FileVersion, ProductVersion, CompanyName, OriginalFilename
```

### 3.2 PE Architecture, Subsystem & CLR Header Check
*(From "x64 Native Tools Command Prompt for VS")*
```cmd
dumpbin /headers stadiacontroller.exe
dumpbin /headers ViGEmClient.dll
```
Check specifically:
- `machine` (`8664` = x64, `14C` = x86)
- `subsystem` (`3` = Windows CUI / console, `2` = Windows GUI)
- Presence of `.NET` / CLR data directory (non-zero indicates .NET; zero indicates native C/C++/Go/Rust)

### 3.3 Imports & Exports Inspection
```cmd
dumpbin /imports stadiacontroller.exe
dumpbin /exports ViGEmClient.dll
dumpbin /imports ViGEmClient.dll
```
Check specifically:
- Whether `stadiacontroller.exe` statically imports `ViGEmClient.dll` via IAT or dynamically loads it via `LoadLibrary` / `GetProcAddress`.
- Whether `stadiacontroller.exe` imports `hid.dll` (`HidD_*`), `setupapi.dll` (`SetupDi*`), or `kernel32.dll` (`CreateFileW`, `ReadFile`, `WriteFile`, `DeviceIoControl`).
- Exact exported symbol set of `ViGEmClient.dll` (e.g., `vigem_target_ds4_*` availability alongside `vigem_target_x360_*`).

### 3.4 Host ViGEmBus & HidHide Driver State Check (Read-Only)
```powershell
Get-PnpDevice | Where-Object { $_.FriendlyName -match 'ViGEm|HidHide' -or $_.InstanceId -match 'VIGEM|HIDHIDE' } | Format-Table Status, Class, FriendlyName, InstanceId -AutoSize
sc.exe query vigembus
sc.exe query HidHide
```

---

## 4. Unresolved Questions (Pending Local Inspection)

1. **PE Architecture & Bitness**: Are both `stadiacontroller.exe` and `ViGEmClient.dll` `x64` (`AMD64`), or is either `x86`? (A `.NET 10` x64 process cannot load an x86 `ViGEmClient.dll` in-process.)
2. **ViGEmClient Version & DS4 Support**: Which exact release of `ViGEmClient.dll` is bundled, and does its export table include `vigem_target_ds4_alloc` / `vigem_target_ds4_update_ex`?
3. **Runtime Origin**: Was this specific `stadiacontroller.exe` compiled from a Go, Rust, or C++ codebase, and does it use `hidapi` or raw Win32 `SetupDi` + overlapped `ReadFile`/`WriteFile`?
4. **CLI Arguments & Config**: What exact command-line flags or environment variables does `stadiacontroller.exe` accept (e.g., `-shell`, `-capture-pressed`, `-assistant-pressed`)?
5. **Transport Coverage**: Does the legacy binary only match USB HID (`VID_18D1&PID_9400`) or also Bluetooth LE/HID descriptors for the post-unlock Stadia Controller firmware?
6. **Code Signing**: Are either `stadiacontroller.exe` or `ViGEmClient.dll` Authenticode-signed, and if so, by whom?

---

## 5. Migration Strategy Decision
Rather than wrapping or reverse-patching `stadiacontroller.exe`, **Stadia Controller Advanced** replaces it with a clean **.NET 10 / C# 13 / WPF** architecture that:
- Uses native Win32 HID / SetupAPI (via explicit P/Invoke in `StadiaController.Infrastructure`) with verified hardware descriptors tested directly against real USB and Bluetooth Stadia & DualShock 4 controllers.
- Abstracts virtual controller emulation behind `IVirtualControllerBackend` so `ViGEmBackend` can be cleanly replaced by a modern virtual HID backend in the future without touching Core, Input, Mapping, or UI layers.
