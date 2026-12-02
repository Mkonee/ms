import express from 'express';
import path from 'path';
import { fileURLToPath } from 'url';
import {
  buildStadiaReportBytes,
  buildVibrationPacket,
  NEUTRAL_INPUT_STATE,
  parseStadiaReport,
  type StadiaReport,
} from './src/stadiaProtocol.ts';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);

export interface CommandBindings {
  shell: string;
  assistantPressed: string;
  assistantReleased: string;
  capturePressed: string;
  captureReleased: string;
}

export interface ActionLogEntry {
  id: number;
  timestamp: string;
  button: 'Assistant' | 'Capture';
  event: 'pressed' | 'released';
  shell: string;
  command: string;
}

type ConnectionSource = 'none' | 'webhid' | 'gamepad' | 'simulator';

const state = {
  emulatorConnected: true,
  controllerConnected: false,
  connectionSource: 'simulator' as ConnectionSource,
  latestReport: parseStadiaReport(buildStadiaReportBytes(NEUTRAL_INPUT_STATE)) as StadiaReport,
  wasAssistantPressed: false,
  wasCapturePressed: false,
  vibration: {
    largeMotor: 0,
    smallMotor: 0,
    packet: buildVibrationPacket(0, 0),
    updatedAt: null as string | null,
  },
  bindings: {
    shell: 'cmd',
    assistantPressed: '',
    assistantReleased: '',
    capturePressed: 'sharex -PrintScreen',
    captureReleased: '',
  } as CommandBindings,
  actionLogs: [] as ActionLogEntry[],
  nextLogId: 1,
};

function recordButtonEdge(
  button: 'Assistant' | 'Capture',
  currentlyPressed: boolean,
  previouslyPressed: boolean,
  ifPressed: string,
  ifReleased: string,
): boolean {
  if (previouslyPressed === currentlyPressed) {
    return previouslyPressed;
  }

  const command = currentlyPressed ? ifPressed.trim() : ifReleased.trim();
  if (command) {
    const entry: ActionLogEntry = {
      id: state.nextLogId++,
      timestamp: new Date().toISOString(),
      button,
      event: currentlyPressed ? 'pressed' : 'released',
      shell: state.bindings.shell.trim() || 'cmd',
      command,
    };
    state.actionLogs.unshift(entry);
    if (state.actionLogs.length > 50) {
      state.actionLogs.length = 50;
    }
  }

  return currentlyPressed;
}

async function startServer() {
  const app = express();
  app.use(express.json());

  app.get('/api/status', (_req, res) => {
    res.json({
      emulatorConnected: state.emulatorConnected,
      controllerConnected: state.controllerConnected,
      connectionSource: state.connectionSource,
      latestReport: state.latestReport,
      vibration: state.vibration,
      bindings: state.bindings,
      actionLogs: state.actionLogs,
    });
  });

  app.post('/api/emulator/connect', (_req, res) => {
    state.emulatorConnected = true;
    res.json({ emulatorConnected: state.emulatorConnected });
  });

  app.post('/api/emulator/disconnect', (_req, res) => {
    state.emulatorConnected = false;
    res.json({ emulatorConnected: state.emulatorConnected });
  });

  app.post('/api/controller/source', (req, res) => {
    const { connected, source } = req.body as {
      connected?: boolean;
      source?: ConnectionSource;
    };
    if (typeof connected === 'boolean') {
      state.controllerConnected = connected;
    }
    if (source && ['none', 'webhid', 'gamepad', 'simulator'].includes(source)) {
      state.connectionSource = source;
    }
    res.json({
      controllerConnected: state.controllerConnected,
      connectionSource: state.connectionSource,
    });
  });

  app.post('/api/report', (req, res) => {
    const { bytes, source } = req.body as {
      bytes?: unknown;
      source?: ConnectionSource;
    };

    if (!Array.isArray(bytes) || !bytes.every((n) => typeof n === 'number' && Number.isFinite(n))) {
      return res.status(400).json({ error: 'bytes must be an array of numbers' });
    }

    try {
      const parsed = parseStadiaReport(bytes);
      state.latestReport = parsed;
      if (source && ['none', 'webhid', 'gamepad', 'simulator'].includes(source)) {
        state.connectionSource = source;
        state.controllerConnected = source === 'webhid' || source === 'gamepad';
      }

      const prevLogCount = state.actionLogs.length;

      state.wasAssistantPressed = recordButtonEdge(
        'Assistant',
        parsed.isAssistantPressed,
        state.wasAssistantPressed,
        state.bindings.assistantPressed,
        state.bindings.assistantReleased,
      );

      state.wasCapturePressed = recordButtonEdge(
        'Capture',
        parsed.isCapturePressed,
        state.wasCapturePressed,
        state.bindings.capturePressed,
        state.bindings.captureReleased,
      );

      const newLogs = state.actionLogs.slice(0, Math.max(0, state.actionLogs.length - prevLogCount));

      res.json({
        emulatorConnected: state.emulatorConnected,
        report: parsed,
        triggeredActions: newLogs,
        actionLogs: state.actionLogs,
      });
    } catch (err) {
      const message = err instanceof Error ? err.message : 'failed to parse Stadia report';
      res.status(400).json({ error: message });
    }
  });

  app.post('/api/vibrate', (req, res) => {
    const { largeMotor, smallMotor } = req.body as {
      largeMotor?: unknown;
      smallMotor?: unknown;
    };

    if (
      typeof largeMotor !== 'number' ||
      typeof smallMotor !== 'number' ||
      !Number.isFinite(largeMotor) ||
      !Number.isFinite(smallMotor)
    ) {
      return res.status(400).json({ error: 'largeMotor and smallMotor must be numbers (0-255)' });
    }

    const packet = buildVibrationPacket(largeMotor, smallMotor);
    state.vibration = {
      largeMotor: packet[1],
      smallMotor: packet[3],
      packet,
      updatedAt: new Date().toISOString(),
    };

    res.json(state.vibration);
  });

  app.get('/api/bindings', (_req, res) => {
    res.json({
      bindings: state.bindings,
      actionLogs: state.actionLogs,
    });
  });

  app.put('/api/bindings', (req, res) => {
    const body = req.body as Partial<CommandBindings>;
    state.bindings = {
      shell: typeof body.shell === 'string' ? body.shell : state.bindings.shell,
      assistantPressed:
        typeof body.assistantPressed === 'string'
          ? body.assistantPressed
          : state.bindings.assistantPressed,
      assistantReleased:
        typeof body.assistantReleased === 'string'
          ? body.assistantReleased
          : state.bindings.assistantReleased,
      capturePressed:
        typeof body.capturePressed === 'string'
          ? body.capturePressed
          : state.bindings.capturePressed,
      captureReleased:
        typeof body.captureReleased === 'string'
          ? body.captureReleased
          : state.bindings.captureReleased,
    };
    res.json({ bindings: state.bindings });
  });

  app.delete('/api/logs', (_req, res) => {
    state.actionLogs = [];
    res.json({ actionLogs: [] });
  });

  if (process.env.NODE_ENV !== 'production') {
    const { createServer: createViteServer } = await import('vite');
    const vite = await createViteServer({
      server: { middlewareMode: true },
      appType: 'spa',
    });
    app.use(vite.middlewares);
  } else {
    const distPath = path.join(__dirname, 'dist');
    app.use(express.static(distPath));
    app.get('*', (_req, res) => {
      res.sendFile(path.join(distPath, 'index.html'));
    });
  }

  const port = 3000;
  app.listen(port, '0.0.0.0', () => {
    console.log(`Stadia Controller bridge listening on http://0.0.0.0:${port}`);
  });
}

startServer().catch((err) => {
  console.error('Failed to start server:', err);
  process.exit(1);
});
