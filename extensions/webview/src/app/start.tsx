import { render } from "preact";
import type { HostTransport } from "../bridge/client";
import { HostClient } from "../bridge/client";
import type { InitialState } from "../bridge/messages";
import { describeError } from "../ui/describeError";
import { ErrorCallout } from "../ui/ErrorCallout";
import { App } from "./App";
import { HostContext } from "./hostContext";
import { applyReducedMotion, applyTheme, dropVsCodeDefaultStyles, followVsCodeTheme } from "./theme";

/**
 * Boots the UI against a host: asks for the initial state, applies the theme and renders.
 * Returns the client so callers (tests, the dev harness) can dispose it.
 */
export async function start(transport: HostTransport, root: HTMLElement): Promise<HostClient> {
  const client = new HostClient(transport);
  document.body.classList.add("g-root");
  if (transport.kind === "vscode") {
    dropVsCodeDefaultStyles();
    followVsCodeTheme();
  }
  client.onNotification("host/themeChanged", ({ theme }) => applyTheme(theme));
  client.onNotification("host/reducedMotionChanged", ({ reducedMotion }) =>
    applyReducedMotion(reducedMotion),
  );

  let initial: InitialState;
  try {
    initial = await client.request("getInitialState", null);
  } catch (error) {
    render(
      <main class="app">
        <ErrorCallout title="The Sagaro Rules panel couldn't start.">
          <p>{describeError(error)}</p>
          <p>Close the panel and open it again. If it keeps happening, check the Sagaro Rules output log.</p>
        </ErrorCallout>
      </main>,
      root,
    );
    return client;
  }

  if (initial.theme) applyTheme(initial.theme);
  render(
    <HostContext.Provider
      value={{
        client,
        projects: initial.projects ?? [],
        ...(initial.workspaceRoot ? { workspaceRoot: initial.workspaceRoot } : {}),
      }}
    >
      <App client={client} initial={initial} />
    </HostContext.Provider>,
    root,
  );
  return client;
}
