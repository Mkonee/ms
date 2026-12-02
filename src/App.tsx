import { useCallback, useEffect, useRef, useState } from 'react';
import {
  Gamepad2,
  Power,
  RotateCcw,
  Terminal,
  Trash2,
  Usb,
  Vibrate,
} from 'lucide-react';
import {
  buildStadiaReportBytes,
  buildVibrationPacket,
  formatHexBytes,
  NEUTRAL_INPUT_STATE,
  parseHexBytes,
  parseStadiaReport,
  STADIA_PRODUCT_ID,
  STADIA_VENDOR_ID,
  XBUTTON_LABELS,
  type DpadDirection,
  type StadiaInputState,
  type StadiaReport,
} from './stadiaProtocol.ts';

interface HIDInputReportEvent extends Event {
  reportId: number;
  data: DataView;
}

interface HIDDeviceLike extends EventTarget {
  opened: boolean;
  productName?: string;
  vendorId: number;
  productId: number;
  open(): Promise<void>;
  close(): Promise<void>;
  sendReport(reportId: number, data: BufferSource): Promise<void>;
}

interface NavigatorWithHID extends Navigator {
  hid?: {
    requestDevice(options: {
      filters: Array<{ vendorId: number; productId: number }>;
    }): Promise<HIDDeviceLike[]>;
  };
}

interface CommandBindings {
  shell: string;
  assistantPressed: string;
  assistantReleased: string;
  capturePressed: string;
  captureReleased: string;
}

interface ActionLogEntry {
  id: number;
  timestamp: string;
  button: 'Assistant' | 'Capture';
  event: 'pressed' | 'released';
  shell: string;
  command: string;
}

const DPAD_OPTIONS: Array<{ value: DpadDirection; label: string }> = [
  { value: 7, label: '↖' },
  { value: 0, label: '↑' },
  { value: 1, label: '↗' },
  { value: 6, label: '←' },
  { value: 8, label: '•' },
  { value: 2, label: '→' },
  { value: 5, label: '↙' },
  { value: 4, label: '↓' },
  { value: 3, label: '↘' },
];

export default function App() {
  const [emulatorConnected, setEmulatorConnected] = useState(true);
  const [inputMode, setInputMode] = useState<'simulator' | 'webhid' | 'gamepad'>('simulator');
  const [deviceName, setDeviceName] = useState<string | null>(null);
  const [inputState, setInputState] = useState<StadiaInputState>(NEUTRAL_INPUT_STATE);
  const [report, setReport] = useState<StadiaReport>(() =>
    parseStadiaReport(buildStadiaReportBytes(NEUTRAL_INPUT_STATE)),
  );
  const [rawHexInput, setRawHexInput] = useState<string>(() =>
    formatHexBytes(buildStadiaReportBytes(NEUTRAL_INPUT_STATE)),
  );
  const [hexError, setHexError] = useState<string | null>(null);
  const [hardwareError, setHardwareError] = useState<string | null>(null);

  const [largeMotor, setLargeMotor] = useState(0);
  const [smallMotor, setSmallMotor] = useState(0);
  const [vibrationPacket, setVibrationPacket] = useState<number[]>(() =>
    buildVibrationPacket(0, 0),
  );

  const [bindings, setBindings] = useState<CommandBindings>({
    shell: 'cmd',
    assistantPressed: '',
    assistantReleased: '',
    capturePressed: 'sharex -PrintScreen',
    captureReleased: '',
  });
  const [bindingsSaved, setBindingsSaved] = useState(false);
  const [actionLogs, setActionLogs] = useState<ActionLogEntry[]>([]);

  const hidDeviceRef = useRef<HIDDeviceLike | null>(null);
  const lastReportBytesRef = useRef<string>('');

  const sendReportBytes = useCallback(
    async (bytes: number[], source: 'simulator' | 'webhid' | 'gamepad') => {
      try {
        const parsed = parseStadiaReport(bytes);
        setReport(parsed);
        setRawHexInput(formatHexBytes(parsed.rawBytes));
        setHexError(null);

        const res = await fetch('/api/report', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ bytes: parsed.rawBytes, source }),
        });

        if (res.ok) {
          const data = (await res.json()) as {
            actionLogs?: ActionLogEntry[];
          };
          if (data.actionLogs) {
            setActionLogs(data.actionLogs);
          }
        }
      } catch (err) {
        setHexError(err instanceof Error ? err.message : 'Invalid Stadia HID report');
      }
    },
    [],
  );

  useEffect(() => {
    fetch('/api/status')
      .then((res) => (res.ok ? res.json() : null))
      .then((data) => {
        if (!data) return;
        setEmulatorConnected(Boolean(data.emulatorConnected));
        if (data.latestReport) {
          setReport(data.latestReport);
          setRawHexInput(formatHexBytes(data.latestReport.rawBytes));
        }
        if (data.vibration) {
          setLargeMotor(data.vibration.largeMotor ?? 0);
          setSmallMotor(data.vibration.smallMotor ?? 0);
          setVibrationPacket(data.vibration.packet ?? buildVibrationPacket(0, 0));
        }
        if (data.bindings) {
          setBindings(data.bindings);
        }
        if (Array.isArray(data.actionLogs)) {
          setActionLogs(data.actionLogs);
        }
      })
      .catch(() => {
        // Ignore initial fetch errors if server is restarting
      });
  }, []);

  const updateSimulatorField = useCallback(
    (patch: Partial<StadiaInputState>) => {
      setInputState((prev) => {
        const next = { ...prev, ...patch };
        const bytes = buildStadiaReportBytes(next);
        void sendReportBytes(bytes, 'simulator');
        return next;
      });
    },
    [sendReportBytes],
  );

  const resetSimulator = useCallback(() => {
    setInputState(NEUTRAL_INPUT_STATE);
    void sendReportBytes(buildStadiaReportBytes(NEUTRAL_INPUT_STATE), 'simulator');
  }, [sendReportBytes]);

  const handleToggleEmulator = async () => {
    const endpoint = emulatorConnected ? '/api/emulator/disconnect' : '/api/emulator/connect';
    const res = await fetch(endpoint, { method: 'POST' });
    if (res.ok) {
      const data = (await res.json()) as { emulatorConnected: boolean };
      setEmulatorConnected(data.emulatorConnected);
    }
  };

  const handleApplyRawHex = () => {
    try {
      const bytes = parseHexBytes(rawHexInput);
      void sendReportBytes(bytes, 'simulator');
    } catch (err) {
      setHexError(err instanceof Error ? err.message : 'Invalid hex input');
    }
  };

  const applyVibration = useCallback(async (large: number, small: number) => {
    setLargeMotor(large);
    setSmallMotor(small);
    const packet = buildVibrationPacket(large, small);
    setVibrationPacket(packet);

    if (hidDeviceRef.current?.opened) {
      try {
        await hidDeviceRef.current.sendReport(
          0x05,
          new Uint8Array([packet[1], packet[2], packet[3], packet[4]]),
        );
      } catch {
        // Ignore transient WebHID write errors
      }
    }

    await fetch('/api/vibrate', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ largeMotor: large, smallMotor: small }),
    });
  }, []);

  const handleTestVibrationPulse = async () => {
    await applyVibration(200, 140);
    setTimeout(() => {
      void applyVibration(0, 0);
    }, 350);
  };

  const handleSaveBindings = async () => {
    const res = await fetch('/api/bindings', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(bindings),
    });
    if (res.ok) {
      setBindingsSaved(true);
      setTimeout(() => setBindingsSaved(false), 1800);
    }
  };

  const handleClearLogs = async () => {
    const res = await fetch('/api/logs', { method: 'DELETE' });
    if (res.ok) {
      setActionLogs([]);
    }
  };

  const handleConnectWebHID = async () => {
    setHardwareError(null);
    const nav = navigator as NavigatorWithHID;
    if (!nav.hid) {
      setHardwareError('WebHID is not supported in this browser. Use Chromium-based browsers or the simulator.');
      return;
    }

    try {
      const devices = await nav.hid.requestDevice({
        filters: [{ vendorId: STADIA_VENDOR_ID, productId: STADIA_PRODUCT_ID }],
      });
      if (devices.length === 0) return;

      const device = devices[0];
      if (!device.opened) {
        await device.open();
      }
      hidDeviceRef.current = device;
      setInputMode('webhid');
      setDeviceName(device.productName || 'Google Stadia Controller');

      device.addEventListener('inputreport', (evt) => {
        const hidEvent = evt as HIDInputReportEvent;
        const view = hidEvent.data;
        const payload = new Uint8Array(view.byteLength + 1);
        payload[0] = hidEvent.reportId || 0x03;
        for (let i = 0; i < view.byteLength; i++) {
          payload[i + 1] = view.getUint8(i);
        }
        const raw = hidEvent.reportId === 0x03 ? Array.from(payload) : Array.from(new Uint8Array(view.buffer, view.byteOffset, view.byteLength));
        const key = raw.join(',');
        if (key !== lastReportBytesRef.current) {
          lastReportBytesRef.current = key;
          void sendReportBytes(raw, 'webhid');
        }
      });
    } catch (err) {
      setHardwareError(err instanceof Error ? err.message : 'Unable to open WebHID device');
    }
  };

  const handleDisconnectHardware = async () => {
    if (hidDeviceRef.current?.opened) {
      await hidDeviceRef.current.close();
    }
    hidDeviceRef.current = null;
    setDeviceName(null);
    setInputMode('simulator');
    await fetch('/api/controller/source', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ connected: false, source: 'simulator' }),
    });
  };

  useEffect(() => {
    if (inputMode !== 'gamepad') return;

    let rafId = 0;
    const poll = () => {
      const pads = navigator.getGamepads ? navigator.getGamepads() : [];
      const pad = Array.from(pads).find((p) => p && p.connected);
      if (pad) {
        setDeviceName(pad.id);
        const up = pad.buttons[12]?.pressed ?? false;
        const down = pad.buttons[13]?.pressed ?? false;
        const left = pad.buttons[14]?.pressed ?? false;
        const right = pad.buttons[15]?.pressed ?? false;

        let dpad: DpadDirection = 8;
        if (up && right) dpad = 1;
        else if (right && down) dpad = 3;
        else if (down && left) dpad = 5;
        else if (left && up) dpad = 7;
        else if (up) dpad = 0;
        else if (right) dpad = 2;
        else if (down) dpad = 4;
        else if (left) dpad = 6;

        const axisToByte = (v: number) => Math.max(0, Math.min(255, Math.round((v + 1) * 127.5)));
        const next: StadiaInputState = {
          dpad,
          a: pad.buttons[0]?.pressed ?? false,
          b: pad.buttons[1]?.pressed ?? false,
          x: pad.buttons[2]?.pressed ?? false,
          y: pad.buttons[3]?.pressed ?? false,
          leftShoulder: pad.buttons[4]?.pressed ?? false,
          rightShoulder: pad.buttons[5]?.pressed ?? false,
          leftTrigger: Math.round((pad.buttons[6]?.value ?? 0) * 255),
          rightTrigger: Math.round((pad.buttons[7]?.value ?? 0) * 255),
          back: pad.buttons[8]?.pressed ?? false,
          start: pad.buttons[9]?.pressed ?? false,
          leftThumb: pad.buttons[10]?.pressed ?? false,
          rightThumb: pad.buttons[11]?.pressed ?? false,
          guide: pad.buttons[16]?.pressed ?? false,
          assistant: pad.buttons[17]?.pressed ?? false,
          capture: pad.buttons[18]?.pressed ?? false,
          leftStickX: axisToByte(pad.axes[0] ?? 0),
          leftStickY: axisToByte(pad.axes[1] ?? 0),
          rightStickX: axisToByte(pad.axes[2] ?? 0),
          rightStickY: axisToByte(pad.axes[3] ?? 0),
        };
        const bytes = buildStadiaReportBytes(next);
        const key = bytes.join(',');
        if (key !== lastReportBytesRef.current) {
          lastReportBytesRef.current = key;
          setInputState(next);
          void sendReportBytes(bytes, 'gamepad');
        }
      }
      rafId = requestAnimationFrame(poll);
    };
    rafId = requestAnimationFrame(poll);
    return () => cancelAnimationFrame(rafId);
  }, [inputMode, sendReportBytes]);

  const activeXButtons = XBUTTON_LABELS.filter(
    ({ flag }) => (report.vigemReport.wButtons & flag) !== 0,
  );

  return (
    <div className="min-h-screen bg-zinc-950 text-zinc-100">
      <header className="border-b border-zinc-800 bg-zinc-900/60">
        <div className="mx-auto flex max-w-6xl flex-wrap items-center justify-between gap-4 px-6 py-4">
          <div className="flex items-center gap-3">
            <div className="flex h-10 w-10 items-center justify-center rounded-lg bg-orange-500/15 text-orange-400">
              <Gamepad2 className="h-5 w-5" />
            </div>
            <div>
              <h1 className="text-lg font-semibold tracking-tight text-zinc-100">
                Stadia Controller
              </h1>
              <p className="text-xs text-zinc-400">
                HID 0x18D1:0x9400 → Xbox 360 (ViGEm XUSB) Bridge
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              onClick={handleConnectWebHID}
              className="inline-flex items-center gap-2 rounded-lg border border-zinc-700 bg-zinc-800 px-3 py-2 text-xs font-medium text-zinc-100 hover:bg-zinc-700"
            >
              <Usb className="h-3.5 w-3.5 text-orange-400" />
              Connect WebHID
            </button>

            <button
              type="button"
              onClick={() => {
                setHardwareError(null);
                setInputMode((m) => (m === 'gamepad' ? 'simulator' : 'gamepad'));
              }}
              className={`inline-flex items-center gap-2 rounded-lg border px-3 py-2 text-xs font-medium ${
                inputMode === 'gamepad'
                  ? 'border-orange-500/50 bg-orange-500/15 text-orange-300'
                  : 'border-zinc-700 bg-zinc-800 text-zinc-200 hover:bg-zinc-700'
              }`}
            >
              <Gamepad2 className="h-3.5 w-3.5" />
              {inputMode === 'gamepad' ? 'Gamepad API Active' : 'Use Browser Gamepad'}
            </button>

            {inputMode !== 'simulator' && (
              <button
                type="button"
                onClick={handleDisconnectHardware}
                className="rounded-lg border border-zinc-700 bg-zinc-900 px-3 py-2 text-xs font-medium text-zinc-300 hover:bg-zinc-800"
              >
                Disconnect ({deviceName || inputMode})
              </button>
            )}

            <button
              type="button"
              onClick={handleToggleEmulator}
              className={`inline-flex items-center gap-2 rounded-lg border px-3 py-2 text-xs font-medium ${
                emulatorConnected
                  ? 'border-emerald-500/40 bg-emerald-500/15 text-emerald-300'
                  : 'border-zinc-700 bg-zinc-900 text-zinc-400 hover:bg-zinc-800'
              }`}
            >
              <Power className="h-3.5 w-3.5" />
              ViGEm X360: {emulatorConnected ? 'Connected' : 'Disconnected'}
            </button>
          </div>
        </div>
        {hardwareError && (
          <div className="mx-auto max-w-6xl px-6 pb-3">
            <p className="rounded-md border border-amber-500/30 bg-amber-500/10 px-3 py-2 text-xs text-amber-300">
              {hardwareError}
            </p>
          </div>
        )}
      </header>

      <main className="mx-auto grid max-w-6xl gap-6 px-6 py-6 lg:grid-cols-12">
        {/* Stadia Input & Simulator */}
        <section className="space-y-6 lg:col-span-7">
          <div className="rounded-xl border border-zinc-800 bg-zinc-900/50 p-5">
            <div className="mb-4 flex items-center justify-between">
              <div>
                <h2 className="text-sm font-semibold text-zinc-100">
                  Stadia Input Controls
                </h2>
                <p className="text-xs text-zinc-400">
                  Source: {inputMode === 'simulator' ? 'Interactive Simulator' : `${inputMode.toUpperCase()} (${deviceName ?? 'Active'})`}
                </p>
              </div>
              <button
                type="button"
                onClick={resetSimulator}
                className="inline-flex items-center gap-1.5 rounded-md border border-zinc-700 bg-zinc-800 px-2.5 py-1.5 text-xs text-zinc-300 hover:bg-zinc-700"
              >
                <RotateCcw className="h-3.5 w-3.5" />
                Reset Neutral
              </button>
            </div>

            {/* Primary & Shoulder Buttons */}
            <div className="grid gap-5 sm:grid-cols-2">
              <div>
                <p className="mb-2 text-xs font-medium text-zinc-400">Face &amp; Shoulder</p>
                <div className="grid grid-cols-4 gap-2">
                  {(
                    [
                      ['a', 'A'],
                      ['b', 'B'],
                      ['x', 'X'],
                      ['y', 'Y'],
                      ['leftShoulder', 'L1 / LB'],
                      ['rightShoulder', 'R1 / RB'],
                      ['leftThumb', 'L3'],
                      ['rightThumb', 'R3'],
                    ] as Array<[keyof StadiaInputState, string]>
                  ).map(([key, label]) => {
                    const active = Boolean(inputState[key]);
                    return (
                      <button
                        key={key}
                        type="button"
                        onClick={() => updateSimulatorField({ [key]: !active })}
                        className={`rounded-lg border px-2 py-2 text-xs font-medium transition ${
                          active
                            ? 'border-orange-500 bg-orange-500/20 text-orange-200'
                            : 'border-zinc-700 bg-zinc-950/70 text-zinc-300 hover:border-zinc-600'
                        }`}
                      >
                        {label}
                      </button>
                    );
                  })}
                </div>

                <p className="mb-2 mt-4 text-xs font-medium text-zinc-400">
                  System &amp; Special
                </p>
                <div className="grid grid-cols-3 gap-2">
                  {(
                    [
                      ['back', 'Options'],
                      ['guide', 'Stadia'],
                      ['start', 'Menu'],
                      ['assistant', 'Assistant'],
                      ['capture', 'Capture'],
                    ] as Array<[keyof StadiaInputState, string]>
                  ).map(([key, label]) => {
                    const active = Boolean(inputState[key]);
                    return (
                      <button
                        key={key}
                        type="button"
                        onClick={() => updateSimulatorField({ [key]: !active })}
                        className={`rounded-lg border px-2 py-2 text-xs font-medium transition ${
                          active
                            ? 'border-orange-500 bg-orange-500/20 text-orange-200'
                            : 'border-zinc-700 bg-zinc-950/70 text-zinc-300 hover:border-zinc-600'
                        }`}
                      >
                        {label}
                      </button>
                    );
                  })}
                </div>
              </div>

              {/* 8-way D-Pad */}
              <div>
                <p className="mb-2 text-xs font-medium text-zinc-400">
                  D-Pad (Byte 1: {inputState.dpad})
                </p>
                <div className="grid max-w-[180px] grid-cols-3 gap-2">
                  {DPAD_OPTIONS.map((opt) => (
                    <button
                      key={opt.value}
                      type="button"
                      onClick={() => updateSimulatorField({ dpad: opt.value })}
                      className={`h-10 rounded-lg border text-sm font-semibold transition ${
                        inputState.dpad === opt.value
                          ? 'border-orange-500 bg-orange-500/20 text-orange-200'
                          : 'border-zinc-700 bg-zinc-950/70 text-zinc-300 hover:border-zinc-600'
                      }`}
                    >
                      {opt.label}
                    </button>
                  ))}
                </div>
              </div>
            </div>

            {/* Analog Sticks & Triggers */}
            <div className="mt-5 grid gap-4 border-t border-zinc-800 pt-4 sm:grid-cols-2">
              <div className="space-y-2">
                <p className="text-xs font-medium text-zinc-400">Left Stick (8-bit HID)</p>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>X: {inputState.leftStickX}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.leftStickX}
                    onChange={(e) =>
                      updateSimulatorField({ leftStickX: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>Y: {inputState.leftStickY}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.leftStickY}
                    onChange={(e) =>
                      updateSimulatorField({ leftStickY: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>L2 Trigger: {inputState.leftTrigger}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.leftTrigger}
                    onChange={(e) =>
                      updateSimulatorField({ leftTrigger: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
              </div>

              <div className="space-y-2">
                <p className="text-xs font-medium text-zinc-400">Right Stick (8-bit HID)</p>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>X: {inputState.rightStickX}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.rightStickX}
                    onChange={(e) =>
                      updateSimulatorField({ rightStickX: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>Y: {inputState.rightStickY}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.rightStickY}
                    onChange={(e) =>
                      updateSimulatorField({ rightStickY: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
                <label className="flex items-center justify-between text-xs text-zinc-300">
                  <span>R2 Trigger: {inputState.rightTrigger}</span>
                  <input
                    type="range"
                    min={0}
                    max={255}
                    value={inputState.rightTrigger}
                    onChange={(e) =>
                      updateSimulatorField({ rightTrigger: Number(e.target.value) })
                    }
                    className="w-40 accent-orange-500"
                  />
                </label>
              </div>
            </div>

            {/* Raw 10-byte HID Report */}
            <div className="mt-5 border-t border-zinc-800 pt-4">
              <label className="block text-xs font-medium text-zinc-400">
                Raw Stadia HID Input Report (10 bytes, Report ID 0x03)
              </label>
              <div className="mt-2 flex gap-2">
                <input
                  type="text"
                  value={rawHexInput}
                  onChange={(e) => setRawHexInput(e.target.value)}
                  className="flex-1 rounded-lg border border-zinc-700 bg-zinc-950 px-3 py-2 font-mono text-xs text-zinc-100 focus:border-orange-500 focus:outline-none"
                />
                <button
                  type="button"
                  onClick={handleApplyRawHex}
                  className="rounded-lg bg-orange-500 px-3 py-2 text-xs font-semibold text-zinc-950 hover:bg-orange-400"
                >
                  Parse &amp; Forward
                </button>
              </div>
              {hexError && <p className="mt-1.5 text-xs text-rose-400">{hexError}</p>}
            </div>
          </div>

          {/* Vibration Output */}
          <div className="rounded-xl border border-zinc-800 bg-zinc-900/50 p-5">
            <div className="mb-3 flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Vibrate className="h-4 w-4 text-orange-400" />
                <h2 className="text-sm font-semibold text-zinc-100">
                  Vibration Feedback (ViGEm → Stadia HID 0x05)
                </h2>
              </div>
              <button
                type="button"
                onClick={handleTestVibrationPulse}
                className="rounded-md border border-zinc-700 bg-zinc-800 px-2.5 py-1 text-xs font-medium text-zinc-200 hover:bg-zinc-700"
              >
                Test Pulse
              </button>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <label className="space-y-1 text-xs text-zinc-300">
                <div className="flex justify-between">
                  <span>Large Motor</span>
                  <span className="font-mono">{largeMotor}</span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={255}
                  value={largeMotor}
                  onChange={(e) => void applyVibration(Number(e.target.value), smallMotor)}
                  className="w-full accent-orange-500"
                />
              </label>

              <label className="space-y-1 text-xs text-zinc-300">
                <div className="flex justify-between">
                  <span>Small Motor</span>
                  <span className="font-mono">{smallMotor}</span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={255}
                  value={smallMotor}
                  onChange={(e) => void applyVibration(largeMotor, Number(e.target.value))}
                  className="w-full accent-orange-500"
                />
              </label>
            </div>

            <div className="mt-3 rounded-lg border border-zinc-800 bg-zinc-950 px-3 py-2 font-mono text-xs text-zinc-300">
              Output Report Bytes: [{formatHexBytes(vibrationPacket)}]
            </div>
          </div>
        </section>

        {/* Right Column: Xbox 360 XUSBReport + Assistant/Capture Bindings */}
        <section className="space-y-6 lg:col-span-5">
          <div className="rounded-xl border border-zinc-800 bg-zinc-900/50 p-5">
            <h2 className="text-sm font-semibold text-zinc-100">
              Emulated Xbox 360 (XUSBReport)
            </h2>
            <p className="mt-0.5 text-xs text-zinc-400">
              {emulatorConnected
                ? 'Target active — receiving translated Stadia reports'
                : 'Target disconnected — reports parsed locally only'}
            </p>

            <div className="mt-4 grid grid-cols-2 gap-3 font-mono text-xs">
              <div className="rounded-lg border border-zinc-800 bg-zinc-950 p-3">
                <div className="text-zinc-500">wButtons</div>
                <div className="mt-1 text-sm font-semibold text-orange-300">
                  0x{report.vigemReport.wButtons.toString(16).padStart(4, '0').toUpperCase()}
                </div>
              </div>
              <div className="rounded-lg border border-zinc-800 bg-zinc-950 p-3">
                <div className="text-zinc-500">Triggers (LT / RT)</div>
                <div className="mt-1 text-sm font-semibold text-zinc-100">
                  {report.vigemReport.bLeftTrigger} / {report.vigemReport.bRightTrigger}
                </div>
              </div>
              <div className="rounded-lg border border-zinc-800 bg-zinc-950 p-3">
                <div className="text-zinc-500">sThumbLX / sThumbLY</div>
                <div className="mt-1 text-sm font-semibold text-zinc-100">
                  {report.vigemReport.sThumbLX}, {report.vigemReport.sThumbLY}
                </div>
              </div>
              <div className="rounded-lg border border-zinc-800 bg-zinc-950 p-3">
                <div className="text-zinc-500">sThumbRX / sThumbRY</div>
                <div className="mt-1 text-sm font-semibold text-zinc-100">
                  {report.vigemReport.sThumbRX}, {report.vigemReport.sThumbRY}
                </div>
              </div>
            </div>

            <div className="mt-4">
              <div className="text-xs font-medium text-zinc-400">Active X360 Buttons</div>
              <div className="mt-2 flex min-h-8 flex-wrap gap-1.5">
                {activeXButtons.length === 0 ? (
                  <span className="text-xs text-zinc-500">None pressed</span>
                ) : (
                  activeXButtons.map((btn) => (
                    <span
                      key={btn.name}
                      className="rounded border border-orange-500/40 bg-orange-500/15 px-2 py-0.5 font-mono text-xs text-orange-200"
                    >
                      {btn.name}
                    </span>
                  ))
                )}
              </div>
            </div>

            <div className="mt-4 flex gap-4 border-t border-zinc-800 pt-3 text-xs">
              <div className="flex items-center gap-2">
                <span className="text-zinc-400">Assistant:</span>
                <span
                  className={`font-mono font-semibold ${
                    report.isAssistantPressed ? 'text-orange-300' : 'text-zinc-500'
                  }`}
                >
                  {report.isAssistantPressed ? 'PRESSED' : 'IDLE'}
                </span>
              </div>
              <div className="flex items-center gap-2">
                <span className="text-zinc-400">Capture:</span>
                <span
                  className={`font-mono font-semibold ${
                    report.isCapturePressed ? 'text-orange-300' : 'text-zinc-500'
                  }`}
                >
                  {report.isCapturePressed ? 'PRESSED' : 'IDLE'}
                </span>
              </div>
            </div>
          </div>

          {/* Assistant & Capture Command Bindings */}
          <div className="rounded-xl border border-zinc-800 bg-zinc-900/50 p-5">
            <div className="mb-3 flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Terminal className="h-4 w-4 text-orange-400" />
                <h2 className="text-sm font-semibold text-zinc-100">
                  Assistant &amp; Capture Hooks
                </h2>
              </div>
              <button
                type="button"
                onClick={handleSaveBindings}
                className="rounded-md bg-zinc-800 px-2.5 py-1 text-xs font-medium text-zinc-200 hover:bg-zinc-700"
              >
                {bindingsSaved ? 'Saved' : 'Save Flags'}
              </button>
            </div>

            <div className="space-y-2.5 text-xs">
              {(
                [
                  ['shell', '--shell'],
                  ['assistantPressed', '--assistant-pressed'],
                  ['assistantReleased', '--assistant-released'],
                  ['capturePressed', '--capture-pressed'],
                  ['captureReleased', '--capture-released'],
                ] as Array<[keyof CommandBindings, string]>
              ).map(([field, flagLabel]) => (
                <label key={field} className="block">
                  <span className="font-mono text-zinc-400">{flagLabel}</span>
                  <input
                    type="text"
                    value={bindings[field]}
                    onChange={(e) =>
                      setBindings((prev) => ({ ...prev, [field]: e.target.value }))
                    }
                    placeholder="Optional command..."
                    className="mt-1 w-full rounded-lg border border-zinc-700 bg-zinc-950 px-3 py-1.5 font-mono text-xs text-zinc-100 focus:border-orange-500 focus:outline-none"
                  />
                </label>
              ))}
            </div>

            <div className="mt-4 border-t border-zinc-800 pt-3">
              <div className="mb-2 flex items-center justify-between">
                <span className="text-xs font-medium text-zinc-400">Triggered Hook Events</span>
                {actionLogs.length > 0 && (
                  <button
                    type="button"
                    onClick={handleClearLogs}
                    className="inline-flex items-center gap-1 text-xs text-zinc-500 hover:text-zinc-300"
                  >
                    <Trash2 className="h-3 w-3" />
                    Clear
                  </button>
                )}
              </div>

              <div className="max-h-40 space-y-1.5 overflow-y-auto">
                {actionLogs.length === 0 ? (
                  <p className="text-xs text-zinc-500">
                    Press Capture or Assistant to trigger bound hooks.
                  </p>
                ) : (
                  actionLogs.map((entry) => (
                    <div
                      key={entry.id}
                      className="rounded-md border border-zinc-800 bg-zinc-950 px-2.5 py-1.5 font-mono text-xs"
                    >
                      <span className="text-orange-300">
                        {entry.button} ({entry.event})
                      </span>{' '}
                      <span className="text-zinc-500">→</span>{' '}
                      <span className="text-zinc-200">
                        {entry.shell} /C {entry.command}
                      </span>
                    </div>
                  ))
                )}
              </div>
            </div>
          </div>
        </section>
      </main>
    </div>
  );
}
