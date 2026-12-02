export const STADIA_VENDOR_ID = 0x18d1;
export const STADIA_PRODUCT_ID = 0x9400;

export const XButton = {
  DpadUp: 1 << 0,
  DpadDown: 1 << 1,
  DpadLeft: 1 << 2,
  DpadRight: 1 << 3,
  Start: 1 << 4,
  Back: 1 << 5,
  LeftThumb: 1 << 6,
  RightThumb: 1 << 7,
  LeftShoulder: 1 << 8,
  RightShoulder: 1 << 9,
  Guide: 1 << 10,
  A: 1 << 12,
  B: 1 << 13,
  X: 1 << 14,
  Y: 1 << 15,
} as const;

export type XButton = (typeof XButton)[keyof typeof XButton];

export const XBUTTON_LABELS: Array<{ flag: XButton; name: string }> = [
  { flag: XButton.A, name: 'A' },
  { flag: XButton.B, name: 'B' },
  { flag: XButton.X, name: 'X' },
  { flag: XButton.Y, name: 'Y' },
  { flag: XButton.LeftShoulder, name: 'LB' },
  { flag: XButton.RightShoulder, name: 'RB' },
  { flag: XButton.LeftThumb, name: 'LS' },
  { flag: XButton.RightThumb, name: 'RS' },
  { flag: XButton.Back, name: 'Back' },
  { flag: XButton.Start, name: 'Start' },
  { flag: XButton.Guide, name: 'Guide' },
  { flag: XButton.DpadUp, name: 'D-Up' },
  { flag: XButton.DpadDown, name: 'D-Down' },
  { flag: XButton.DpadLeft, name: 'D-Left' },
  { flag: XButton.DpadRight, name: 'D-Right' },
];

export interface XUSBReport {
  wButtons: number;
  bLeftTrigger: number;
  bRightTrigger: number;
  sThumbLX: number;
  sThumbLY: number;
  sThumbRX: number;
  sThumbRY: number;
}

export interface StadiaReport {
  vigemReport: XUSBReport;
  isAssistantPressed: boolean;
  isCapturePressed: boolean;
  rawBytes: number[];
}

export type DpadDirection = 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8;

export interface StadiaInputState {
  dpad: DpadDirection;
  a: boolean;
  b: boolean;
  x: boolean;
  y: boolean;
  leftShoulder: boolean;
  rightShoulder: boolean;
  leftThumb: boolean;
  rightThumb: boolean;
  back: boolean;
  start: boolean;
  guide: boolean;
  assistant: boolean;
  capture: boolean;
  leftStickX: number; // 0..255 (128 neutral)
  leftStickY: number; // 0..255 (128 neutral)
  rightStickX: number; // 0..255 (128 neutral)
  rightStickY: number; // 0..255 (128 neutral)
  leftTrigger: number; // 0..255
  rightTrigger: number; // 0..255
}

export const NEUTRAL_INPUT_STATE: StadiaInputState = {
  dpad: 8,
  a: false,
  b: false,
  x: false,
  y: false,
  leftShoulder: false,
  rightShoulder: false,
  leftThumb: false,
  rightThumb: false,
  back: false,
  start: false,
  guide: false,
  assistant: false,
  capture: false,
  leftStickX: 0x80,
  leftStickY: 0x80,
  rightStickX: 0x80,
  rightStickY: 0x80,
  leftTrigger: 0,
  rightTrigger: 0,
};

function toInt16(value: number): number {
  return (value << 16) >> 16;
}

function clampByte(value: number): number {
  return Math.max(0, Math.min(255, Math.round(value))) & 0xff;
}

export function convertAxisValue(value: number): number {
  const byteVal = value & 0xff;
  const converted = (byteVal << 8) | ((byteVal << 1) & 0b1111);
  return converted === 0xfffe ? 0xffff : converted;
}

export function parseStadiaReport(input: number[] | Uint8Array): StadiaReport {
  const raw = Array.from(input, (b) => b & 0xff);
  const start = raw.length > 0 && raw[0] === 0 ? 1 : 0;
  const data = raw.slice(start);

  if (data.length < 10 || data[0] !== 0x03) {
    throw new Error(`unknown report format; raw report was [${data.join(', ')}]`);
  }

  let wButtons = 0;
  const dpad = data[1];
  const b0 = data[2];
  const b1 = data[3];

  const maybeSet = (button: XButton, bits: number) => {
    if (bits !== 0) {
      wButtons |= button;
    }
  };

  maybeSet(XButton.A, b1 & 0b0100_0000);
  maybeSet(XButton.B, b1 & 0b0010_0000);
  maybeSet(XButton.X, b1 & 0b0001_0000);
  maybeSet(XButton.Y, b1 & 0b0000_1000);
  maybeSet(XButton.LeftShoulder, b1 & 0b0000_0100);
  maybeSet(XButton.RightShoulder, b1 & 0b0000_0010);
  maybeSet(XButton.LeftThumb, b1 & 0b0000_0001);
  maybeSet(XButton.RightThumb, b0 & 0b1000_0000);
  maybeSet(XButton.Back, b0 & 0b0100_0000);
  maybeSet(XButton.Start, b0 & 0b0010_0000);
  maybeSet(XButton.Guide, b0 & 0b0001_0000);

  const isAssistantPressed = (b0 & 0b0000_0001) !== 0;
  const isCapturePressed = (b0 & 0b0000_0010) !== 0;

  switch (dpad) {
    case 0:
      wButtons |= XButton.DpadUp;
      break;
    case 1:
      wButtons |= XButton.DpadUp | XButton.DpadRight;
      break;
    case 2:
      wButtons |= XButton.DpadRight;
      break;
    case 3:
      wButtons |= XButton.DpadRight | XButton.DpadDown;
      break;
    case 4:
      wButtons |= XButton.DpadDown;
      break;
    case 5:
      wButtons |= XButton.DpadDown | XButton.DpadLeft;
      break;
    case 6:
      wButtons |= XButton.DpadLeft;
      break;
    case 7:
      wButtons |= XButton.DpadLeft | XButton.DpadUp;
      break;
    case 8:
      break;
    default:
      throw new Error(`unknown dpad value in report: ${dpad}`);
  }

  const axes = [data[4], data[5], data[6], data[7]];
  for (let i = 0; i < axes.length; i++) {
    if (axes[i] <= 0x7f && axes[i] > 0x00) {
      axes[i] -= 1;
    }
  }

  const thumbLX = convertAxisValue(axes[0]) - 0x8000;
  let thumbLY = -convertAxisValue(axes[1]) + 0x7fff;
  const thumbRX = convertAxisValue(axes[2]) - 0x8000;
  let thumbRY = -convertAxisValue(axes[3]) + 0x7fff;

  if (thumbLY === -1) thumbLY = 0;
  if (thumbRY === -1) thumbRY = 0;

  return {
    vigemReport: {
      wButtons: wButtons >>> 0,
      bLeftTrigger: data[8],
      bRightTrigger: data[9],
      sThumbLX: toInt16(thumbLX),
      sThumbLY: toInt16(thumbLY),
      sThumbRX: toInt16(thumbRX),
      sThumbRY: toInt16(thumbRY),
    },
    isAssistantPressed,
    isCapturePressed,
    rawBytes: data.slice(0, 10),
  };
}

export function buildStadiaReportBytes(state: StadiaInputState): number[] {
  let b0 = 0;
  let b1 = 0;

  if (state.a) b1 |= 0b0100_0000;
  if (state.b) b1 |= 0b0010_0000;
  if (state.x) b1 |= 0b0001_0000;
  if (state.y) b1 |= 0b0000_1000;
  if (state.leftShoulder) b1 |= 0b0000_0100;
  if (state.rightShoulder) b1 |= 0b0000_0010;
  if (state.leftThumb) b1 |= 0b0000_0001;

  if (state.rightThumb) b0 |= 0b1000_0000;
  if (state.back) b0 |= 0b0100_0000;
  if (state.start) b0 |= 0b0010_0000;
  if (state.guide) b0 |= 0b0001_0000;
  if (state.capture) b0 |= 0b0000_0010;
  if (state.assistant) b0 |= 0b0000_0001;

  return [
    0x03,
    state.dpad,
    b0,
    b1,
    clampByte(state.leftStickX),
    clampByte(state.leftStickY),
    clampByte(state.rightStickX),
    clampByte(state.rightStickY),
    clampByte(state.leftTrigger),
    clampByte(state.rightTrigger),
  ];
}

export function buildVibrationPacket(largeMotor: number, smallMotor: number): number[] {
  const large = clampByte(largeMotor);
  const small = clampByte(smallMotor);
  return [0x05, large, large, small, small];
}

export function formatHexBytes(bytes: number[]): string {
  return bytes.map((b) => b.toString(16).padStart(2, '0').toUpperCase()).join(' ');
}

export function parseHexBytes(hex: string): number[] {
  const tokens = hex
    .trim()
    .split(/[\s,]+/)
    .filter(Boolean);
  if (tokens.length === 0) {
    throw new Error('empty hex string');
  }
  return tokens.map((token) => {
    const clean = token.startsWith('0x') || token.startsWith('0X') ? token.slice(2) : token;
    if (!/^[0-9a-fA-F]{1,2}$/.test(clean)) {
      throw new Error(`invalid byte "${token}"`);
    }
    return parseInt(clean, 16);
  });
}
