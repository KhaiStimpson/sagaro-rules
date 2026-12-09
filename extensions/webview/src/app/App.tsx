import { useCallback, useEffect, useRef, useState } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { InitialState, ViewState } from "../bridge/messages";
import { DiscoveryPanel } from "../discovery/DiscoveryPanel";
import { RuleEditor } from "../editor/RuleEditor";
import type { RuleForm } from "../editor/ruleForm";
import type { Suggestion } from "../protocol/types";
import type { PersistedState } from "./persisted";
import { parsePersisted } from "./persisted";
import { StatusStrip } from "./StatusStrip";
import { useServerState } from "./useServerState";

export type AppProps = {
  client: HostClient;
  initial: InitialState;
};

type Screen = {
  state: ViewState;
  /** Bumps on every navigation so the view remounts with fresh state. */
  key: number;
  /** navigate role: deeper (forward), back up, or a peer swap from the host. */
  direction: "forward" | "back" | "none";
  /** The editor was opened from discovery, so it offers a way back. */
  fromDiscovery: boolean;
  savedForm?: RuleForm;
};

const SAVE_DELAY_MS = 400;

function initialScreen(initial: InitialState, persisted: PersistedState | undefined): Screen {
  if (persisted) {
    const screen: Screen = { state: persisted.view, key: 0, direction: "none", fromDiscovery: false };
    if (persisted.form) screen.savedForm = persisted.form;
    return screen;
  }
  return { state: initial.view, key: 0, direction: "none", fromDiscovery: false };
}

/** The webview app: one view at a time (chosen by the host), with the server status strip. */
export function App({ client, initial }: AppProps) {
  const [screen, setScreen] = useState<Screen>(() =>
    initialScreen(initial, parsePersisted(initial.persisted ?? client.loadState())),
  );
  const server = useServerState(client, initial.server);
  const saveTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  useEffect(() => {
    const off = client.onNotification("host/navigate", (state) =>
      setScreen((s) => ({ state, key: s.key + 1, direction: "none", fromDiscovery: false })),
    );
    // Subscribed: the host may now send notifications.
    client.notify("ready", null);
    return off;
  }, [client]);

  const persist = useCallback(
    (state: PersistedState) => {
      clearTimeout(saveTimer.current);
      saveTimer.current = setTimeout(() => client.saveState(state), SAVE_DELAY_MS);
    },
    [client],
  );

  useEffect(() => {
    if (screen.state.view === "discovery") persist({ view: screen.state });
  }, [screen.state, persist]);

  useEffect(() => () => clearTimeout(saveTimer.current), []);

  const onFormChange = useCallback(
    (form: RuleForm) => {
      if (screen.state.view === "ruleEditor") persist({ view: screen.state, form });
    },
    [screen.state, persist],
  );

  const createFromSuggestion = useCallback((s: Suggestion) => {
    const draft = { ...s.draft, title: s.draft.title ?? s.title };
    setScreen((prev) => ({
      state: { view: "ruleEditor", mode: "create", draft },
      key: prev.key + 1,
      direction: "forward",
      fromDiscovery: true,
    }));
  }, []);

  const backToDiscovery = useCallback(() => {
    setScreen((prev) => ({
      state: { view: "discovery" },
      key: prev.key + 1,
      direction: "back",
      fromDiscovery: false,
    }));
  }, []);

  const view = screen.state;
  return (
    <div class="app">
      <main class={`view nav-${screen.direction}`} key={screen.key}>
        {view.view === "ruleEditor" ? (
          <RuleEditor
            view={view}
            savedForm={screen.savedForm}
            onFormChange={onFormChange}
            onBack={screen.fromDiscovery ? backToDiscovery : undefined}
          />
        ) : (
          <DiscoveryPanel onCreateRule={createFromSuggestion} />
        )}
      </main>
      <StatusStrip client={client} server={server} />
    </div>
  );
}
