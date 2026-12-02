# Bluetooth Guide (Stadia & DualShock 4)

## Google Stadia Controller (Bluetooth LE)
- **Firmware Requirement**: Google's official web-based Stadia Controller Bluetooth conversion tool ended on **December 31, 2024**. **Stadia Controller Advanced** does **not** flash, unlock, or modify controller firmware.
- **Supported Scope**: Controllers that already have Google's unlocked Bluetooth LE HID firmware can connect via Windows 11 Bluetooth settings and be read by `StadiaBluetoothInputProvider`.
- **Known Limitations**:
  - Over Bluetooth LE, HID output report descriptors for vibration (`0x05`) may not be exposed by all Windows BLE HID stacks. `StadiaBluetoothInputProvider` inspects `OutputReportByteLength` and skips rumble cleanly rather than throwing errors.
  - Stadia hardware has no gyroscope, accelerometer, touchpad, or DS4-style lightbar; `Controller Tester` displays `Not available` for those fields.

## Sony DualShock 4 (Bluetooth)
- **Dual Protocol Handling**:
  - **Extended Mode (`0x11`, 78 bytes)**: Provides full sticks, D-pad, buttons, analog triggers, battery %, gyro/accelerometer, and touchpad finger coordinates, plus CRC-32-verified `0x11` output reports for rumble and lightbar.
  - **Basic Mode (`0x01`, 10 bytes)**: Some Windows Bluetooth stacks deliver short `0x01` reports prior to extended mode activation. `DualShock4BluetoothReportParser` decodes sticks, buttons, and triggers accurately and marks battery, motion, and touchpad as **`Not available`** rather than fabricating values.
