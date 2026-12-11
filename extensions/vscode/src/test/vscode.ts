/*
 * A small stand-in for the `vscode` module (aliased in vitest.config.mts). Only what the unit
 * tests touch; anything else is undefined on purpose, so an untested dependency fails loudly.
 */

export enum ColorThemeKind {
  Light = 1,
  Dark = 2,
  HighContrast = 3,
  HighContrastLight = 4,
}

export enum ViewColumn {
  Active = -1,
  Beside = -2,
  One = 1,
}

type Listener<T> = (value: T) => void;

export class EventEmitter<T> {
  private readonly listeners = new Set<Listener<T>>();
  readonly event = (listener: Listener<T>) => {
    this.listeners.add(listener);
    return { dispose: () => this.listeners.delete(listener) };
  };
  fire(value: T): void {
    for (const listener of this.listeners) listener(value);
  }
}

export class Uri {
  private constructor(readonly fsPath: string) {}
  static file(path: string): Uri {
    return new Uri(path);
  }
  static joinPath(base: Uri, ...parts: string[]): Uri {
    return new Uri([base.fsPath, ...parts].join("/"));
  }
  toString(): string {
    return `file://${this.fsPath}`;
  }
}

/** Settings the tests set: `settings["sagaroRules"]["trace"] = "verbose"`. */
export const settings: Record<string, Record<string, unknown>> = {};

const configChanged = new EventEmitter<{ affectsConfiguration(section: string): boolean }>();

export const workspace = {
  getConfiguration(section: string) {
    return {
      get<T>(key: string): T | undefined {
        return settings[section]?.[key] as T | undefined;
      },
    };
  },
  onDidChangeConfiguration: configChanged.event,
  /** Test helper: change one setting and fire onDidChangeConfiguration. */
  fireConfigChange(section: string, key: string, value: unknown): void {
    settings[section] = { ...settings[section], [key]: value };
    configChanged.fire({ affectsConfiguration: (s) => s === `${section}.${key}` || s === section });
  },
};

export type FakePanel = {
  title: string;
  viewType: string;
  revealed: number;
  disposed: boolean;
  posted: unknown[];
  receive(message: unknown): void;
  dispose(): void;
  webview: {
    html: string;
    cspSource: string;
    postMessage(message: unknown): Promise<boolean>;
    asWebviewUri(uri: Uri): Uri;
    onDidReceiveMessage(listener: Listener<unknown>): { dispose(): void };
  };
  reveal(): void;
  onDidDispose(listener: Listener<void>): { dispose(): void };
  iconPath?: unknown;
};

export const createdPanels: FakePanel[] = [];
const themeChanged = new EventEmitter<{ kind: ColorThemeKind }>();

export const window = {
  activeColorTheme: { kind: ColorThemeKind.Dark },
  onDidChangeActiveColorTheme: themeChanged.event,
  /** Test helper: switch the colour theme. */
  fireThemeChange(kind: ColorThemeKind): void {
    window.activeColorTheme = { kind };
    themeChanged.fire({ kind });
  },
  createWebviewPanel(viewType: string, title: string): FakePanel {
    const messages = new EventEmitter<unknown>();
    const disposed = new EventEmitter<void>();
    const panel: FakePanel = {
      title,
      viewType,
      revealed: 0,
      disposed: false,
      posted: [],
      receive: (message) => messages.fire(message),
      dispose: () => {
        panel.disposed = true;
        disposed.fire();
      },
      webview: {
        html: "",
        cspSource: "vscode-resource:",
        postMessage: async (message) => {
          panel.posted.push(message);
          return true;
        },
        asWebviewUri: (uri) => uri,
        onDidReceiveMessage: messages.event,
      },
      reveal: () => {
        panel.revealed++;
      },
      onDidDispose: disposed.event,
    };
    createdPanels.push(panel);
    return panel;
  },
};
