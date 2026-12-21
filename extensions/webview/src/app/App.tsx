import { useCallback, useEffect, useRef, useState } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { InitialState, RuleEditorView, ViewState } from "../bridge/messages";
import { DiscoveryPanel } from "../discovery/DiscoveryPanel";
import { RuleEditor } from "../editor/RuleEditor";
import type { RuleForm } from "../editor/ruleForm";
import type { RuleSummary, Suggestion } from "../protocol/types";
import { RulesPanel } from "../rules/RulesPanel";
import { describeError } from "../ui/describeError";
import { ErrorCallout } from "../ui/ErrorCallout";
import { CapabilitiesContext, useHostCapabilities } from "./capabilities";
import type { PersistedState } from "./persisted";
import { parsePersisted, viewKey } from "./persisted";
import { StatusStrip } from "./StatusStrip";
import { useServerState } from "./useServerState";

export type AppProps = {
  client: HostClient;
  initial: InitialState;
};

/** Where the editor's back button goes, when it was opened from a list in the same page. */
type BackTo = "discovery" | "rules";

type Screen = {
  state: ViewState;
  /** Bumps on every navigation so the view remounts with fresh state. */
  key: number;
  /** navigate role: deeper (forward), back up, or a peer swap from the host. */
  direction: "forward" | "back" | "none";
  /** The editor was opened from a list, so it offers a way back. */
  backTo?: BackTo;
  savedForm?: RuleForm;
};

const SAVE_DELAY_MS = 400;

const BACK_LABELS: Record<BackTo, string> = {
  discovery: "Back to suggestions",
  rules: "Back to rules",
};

function initialScreen(initial: InitialState, persisted: PersistedState | undefined): Screen {
  if (persisted && (persisted.requested ?? viewKey(initial.view)) === viewKey(initial.view)) {
    const screen: Screen = { state: persisted.view, key: 0, direction: "none" };
    if (persisted.form) screen.savedForm = persisted.form;
    return screen;
  }
  return { state: initial.view, key: 0, direction: "none" };
}

/** The webview app: one view at a time (chosen by the host), with the server status strip. */
export function App({ client, initial }: AppProps) {
  const [screen, setScreen] = useState<Screen>(() =>
    initialScreen(initial, parsePersisted(initial.persisted ?? client.loadState())),
  );
  const [openError, setOpenError] = useState<string | undefined>(undefined);
  const server = useServerState(client, initial.server);
  const capabilities = useHostCapabilities(client, initial.capabilities);
  const requested = useRef(viewKey(initial.view));
  const saveTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  useEffect(() => {
    const off = client.onNotification("host/navigate", (state) => {
      requested.current = viewKey(state);
      setScreen((s) => ({ state, key: s.key + 1, direction: "none" }));
    });
    // Subscribed: the host may now send notifications.
    client.notify("ready", null);
    return off;
  }, [client]);

  const persist = useCallback(
    (state: PersistedState) => {
      clearTimeout(saveTimer.current);
      saveTimer.current = setTimeout(
        () => client.saveState({ ...state, requested: requested.current }),
        SAVE_DELAY_MS,
      );
    },
    [client],
  );

  useEffect(() => {
    if (screen.state.view !== "ruleEditor") persist({ view: screen.state });
  }, [screen.state, persist]);

  useEffect(() => () => clearTimeout(saveTimer.current), []);

  const onFormChange = useCallback(
    (form: RuleForm) => {
      if (screen.state.view === "ruleEditor") persist({ view: screen.state, form });
    },
    [screen.state, persist],
  );

  const forward = useCallback((state: RuleEditorView, backTo: BackTo) => {
    setOpenError(undefined);
    setScreen((prev) => ({ state, key: prev.key + 1, direction: "forward", backTo }));
  }, []);

  const createFromSuggestion = useCallback(
    (s: Suggestion) => {
      const draft = { ...s.draft, title: s.draft.title ?? s.title };
      forward({ view: "ruleEditor", mode: "create", draft }, "discovery");
    },
    [forward],
  );

  const editRule = useCallback(
    async (rule: RuleSummary) => {
      try {
        const read = await client.request("readRule", { path: rule.path });
        forward(
          {
            view: "ruleEditor",
            mode: "edit",
            draft: read.draft,
            layer: read.layer,
            projectPath: read.projectPath,
            rulePath: rule.path,
          },
          "rules",
        );
      } catch (error) {
        setOpenError(describeError(error));
      }
    },
    [client, forward],
  );

  const back = useCallback((to: BackTo) => {
    setScreen((prev) => ({ state: { view: to }, key: prev.key + 1, direction: "back" }));
  }, []);

  const view = screen.state;
  const backTo = screen.backTo;
  return (
    <CapabilitiesContext.Provider value={capabilities}>
      <div class="app">
        <main class={`view nav-${screen.direction}`} key={screen.key}>
          {view.view === "ruleEditor" ? (
            <RuleEditor
              view={view}
              savedForm={screen.savedForm}
              onFormChange={onFormChange}
              onBack={backTo ? () => back(backTo) : undefined}
              backLabel={backTo ? BACK_LABELS[backTo] : undefined}
            />
          ) : view.view === "rules" ? (
            <>
              {openError ? (
                <div class="app-callout">
                  <ErrorCallout title="Couldn't open the rule.">
                    <p>{openError}</p>
                  </ErrorCallout>
                </div>
              ) : null}
              <RulesPanel
                focus={view.focus}
                onCreateRule={() => forward({ view: "ruleEditor", mode: "create" }, "rules")}
                onEditRule={(rule) => void editRule(rule)}
              />
            </>
          ) : (
            <DiscoveryPanel onCreateRule={createFromSuggestion} />
          )}
        </main>
        <StatusStrip client={client} server={server} />
      </div>
    </CapabilitiesContext.Provider>
  );
}
