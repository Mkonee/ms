# Hardware & Integration Test Plan (Windows 11 x64)

> **Policy**: Automated `xUnit` tests validate synthetic HID fixtures and service logic only. Physical hardware items below must remain **`Not tested`** until executed and recorded on real Windows 11 x64 hardware with physical controllers.

## Prerequisites
1. Windows 11 x64 (22H2/23H2/24H2 or newer) with `.NET 10` x64 SDK installed.
2. `ViGEmBus` driver installed manually by the user and x64 `ViGEmClient.dll` placed alongside the app binary.
3. Optional: `HidHide` installed manually for double-input prevention test.
4. Windows built-in `joy.cpl` ("Set up USB game controllers").

---

## Test Procedures

### 1. Stadia USB & Bluetooth Verification
- Connect Google Stadia Controller (`VID_18D1&PID_9400`) over USB-C and verify `Dashboard` + `Controller Tester` display the Stadia layout, all face/shoulder/D-pad/Assistant/Capture buttons, sticks (`-1..+1`), and analog triggers (`0..1`).
- Pair an unlocked Stadia Controller over Bluetooth LE, verify `ConnectionTransport.Bluetooth`, verify controls work, and confirm unsupported sensors (battery/motion/touchpad) display `Not available`.

### 2. DualShock 4 USB & Bluetooth Verification
- Connect Sony DualShock 4 (`VID_054C`, `PID_05C4` or `0x09CC`) over USB and verify `0x01` 64-byte extended report decoding (sticks, buttons, triggers, battery %, gyro/accel, touchpad).
- Pair DualShock 4 over Bluetooth and verify `0x11` 78-byte extended decoding (or honest `Not available` sensor states if the Windows BT HID stack delivers basic `0x01` reports).

### 3. Virtual Output & `joy.cpl` Verification
- Launch `joy.cpl` (`Win+R` -> `joy.cpl`).
- With Xbox 360 selected, confirm `Controller (Xbox 360 For Windows)` appears and responds accurately to physical inputs.
- Switch output to DualShock 4 at runtime and confirm the Xbox 360 virtual device disappears cleanly and `Wireless Controller` appears without stuck inputs.

### 4. Double-Input / HidHide Verification
- Open a game or `joy.cpl` with both physical Stadia/DS4 and virtual Xbox 360 visible.
- In `Driver Manager`, check explicit consent and hide the selected physical controller. Confirm only the virtual controller remains visible to `joy.cpl` while Stadia Controller Advanced still reads input. Click `Unhide All (Undo)` and verify physical device visibility is restored.

### 5. Hot-Disconnect While Holding Inputs
- Hold Left Stick full right + `A` + `RT` pressed, then physically unplug the USB cable (or power off BT controller).
- Verify `joy.cpl` immediately returns all axes/triggers/buttons to neutral (`0`) with zero stuck inputs and no crash.

### 6. Shutdown With Active Output & Missing Driver Test
- Close the app while virtual output is active -> confirm virtual controller unplugs cleanly from `joy.cpl`.
- Test on a machine without `ViGEmBus` (or with `vigembus` stopped) -> confirm `Dashboard` and `Driver Manager` clearly report `NotInstalled` / unavailable without crashing or installing drivers.

---

## Execution Result Table

| Test name | Hardware used | Connection method | Expected result | Actual result | Pass / Fail / Not tested | Notes |
|---|---|---|---|---|---|---|
| Stadia USB input & X360 output | Google Stadia Controller | USB-C | All buttons, sticks, triggers, and rumble map to virtual Xbox 360 in `joy.cpl` | Pending physical run | Not tested | Requires physical Stadia controller on Windows 11 |
| Stadia Bluetooth input | Google Stadia Controller (unlocked BT firmware) | Bluetooth LE | Controls map cleanly; missing gyro/touchpad/battery shown as `Not available` | Pending physical run | Not tested | Requires firmware already unlocked prior to Dec 31, 2024 |
| DualShock 4 USB input | Sony DualShock 4 | USB | Extended `0x01` 64-byte telemetry (buttons, sticks, triggers, gyro, touchpad, battery) works | Pending physical run | Not tested | Requires physical DS4 |
| DualShock 4 Bluetooth input | Sony DualShock 4 | Bluetooth | `0x11` 78-byte extended or `0x01` basic mode handled without fabricated sensors | Pending physical run | Not tested | Requires physical DS4 + Windows BT |
| Runtime Xbox 360 ↔ DS4 output switch | Stadia / DS4 | USB | Old virtual target neutralizes & unplugs before new target attaches | Pending physical run | Not tested | Verify via `joy.cpl` |
| HidHide consent & undo check | Stadia / DS4 + HidHide | USB | Physical HID hidden only after explicit consent; `Unhide All` restores visibility | Pending physical run | Not tested | Never hides virtual ViGEm targets |
| Hot-disconnect while holding buttons | Stadia / DS4 | USB | Virtual output resets immediately to neutral (`0`); no crash | Pending physical run | Not tested | Hold `A` + stick + trigger and unplug |
| Graceful shutdown with active output | Stadia / DS4 | USB | Virtual target neutralizes and removes cleanly on app close | Pending physical run | Not tested | Verify in `joy.cpl` |
| Missing ViGEmBus driver handling | Windows 11 x64 VM/host without ViGEmBus | N/A | App boots cleanly, shows `NotInstalled` + manual guidance, no silent install | Pending physical run | Not tested | Verify no unhandled exceptions |
