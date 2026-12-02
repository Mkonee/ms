# Controller Support Matrix

This matrix explicitly separates **Implemented** software capabilities from **Tested** (synthetic unit tests vs physical hardware), **Not tested**, and **Unsupported** items.

| Feature / Hardware | Implemented | Synthetic Unit Tests | Physical Hardware Tested | Status / Notes |
|---|---|---|---|---|
| Google Stadia Controller (USB `0x18D1:0x9400`) | Yes | Yes (`ParserAndNormalizerTests`) | No (`Not tested` on physical device) | Report ID `0x03`, buttons, Assistant/Capture, sticks, analog triggers, `0x05` rumble |
| Google Stadia Controller (Bluetooth LE) | Yes | Partial (shared `0x03` parser) | No (`Not tested` on physical device) | Requires already-unlocked BT firmware (official tool ended Dec 31, 2024) |
| Stadia Firmware Conversion / Flashing | No | N/A | N/A | **Unsupported** by design |
| Sony DualShock 4 (USB `0x054C:0x05C4 / 0x09CC / 0x0BA0`) | Yes | Yes (`ParserAndNormalizerTests`) | No (`Not tested` on physical device) | Extended `0x01` 64-byte input + `0x05` rumble/lightbar |
| Sony DualShock 4 (Bluetooth `0x11` & basic `0x01`) | Yes | Yes (`ParserAndNormalizerTests`) | No (`Not tested` on physical device) | CRC-32 `0x11` output; short `0x01` reports missing sensors as `Not available` |
| Virtual Xbox 360 Output (`ViGEmBackend`) | Yes | Yes (Translator + Fake backend tests) | No (`Not tested` against real `ViGEmBus`) | Requires user-installed `ViGEmBus` + x64 `ViGEmClient.dll` |
| Virtual DualShock 4 Output (`ViGEmBackend`) | Yes | Yes (Translator + Fake backend tests) | No (`Not tested` against real `ViGEmBus`) | Touchpad/gyro stay neutral when physical input lacks them |
| Mapping Engine (Dead-zones, Curves, Inversion, Profiles) | Yes | Yes (`CoreAndMappingTests`) | N/A (Pure logic) | Radial/axial dead-zones, Linear/Quadratic/Cubic/S-Curve, JSON v1 |
| Optional HidHide Integration | Yes | Yes (Consent & virtual-ID guardrails) | No (`Not tested` against real `HidHideCLI`) | Requires explicit user consent; supports full undo |
