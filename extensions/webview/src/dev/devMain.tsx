/*
 * Entry for dev/index.html: the real UI against the mock host, configured from the query string.
 *
 *   ?view=create|edit|discovery|rules  which view the host asks for (default create)
 *   &focus=SR4003                 the rule the rules view highlights
 *   &store=off                    a v1 server (or the store off): repo and project layers only
 *   &theme=dark|light             Gauge theme (default dark)
 *   &server=ready|partial|loading|starting|failed
 *   &latency=150                  simulated round trip in ms
 *   &fail=discover,previewMatches methods that fail
 *   &slow=discover                methods that take a minute (to show loading states)
 *   &empty=1                      discovery finds nothing
 */
import "../styles/gauge/theme.css";
import "../styles/gauge/components.css";
import "../styles/app.css";
import { start } from "../app/start";
import type { InitialState, RequestMethod, ServerSnapshot, ViewState } from "../bridge/messages";
import { SERVER_METHODS } from "../protocol/methods";
import { PROJECTS, ROOT, WORKSPACE_LOADED } from "./fixtures";
import { createMockHost } from "./mockHost";

const query = new URLSearchParams(location.search);

function view(): ViewState {
  switch (query.get("view")) {
    case "discovery":
      return { view: "discovery" };
    case "rules": {
      const focus = query.get("focus");
      return focus ? { view: "rules", focus } : { view: "rules" };
    }
    case "edit":
      return {
        view: "ruleEditor",
        mode: "edit",
        rulePath: `${ROOT}/.sagaro/rules/SR0002-no-datetime-now.yaml`,
        draft: {
          id: "SR0002",
          title: "Don't use DateTime.Now",
          severity: "warning",
          message: "Use IClock.Now instead of DateTime.Now so time can be faked in tests",
          match: "System.DateTime.Now",
        },
      };
    default:
      return { view: "ruleEditor", mode: "create" };
  }
}

function server(): ServerSnapshot {
  switch (query.get("server")) {
    case "starting":
      return { status: "starting" };
    case "loading":
      return {
        status: "loading",
        progress: { stage: "load", message: "Loading Contoso.Billing", done: 2, total: 3 },
      };
    case "failed":
      return {
        status: "failed",
        message:
          "Couldn't load Contoso.sln: MSBuild couldn't find the .NET SDK pinned in global.json (9.0.100).",
      };
    case "partial":
      return {
        status: "ready",
        workspaceLoaded: { ...WORKSPACE_LOADED, projectsNotLoaded: ["Contoso.Web", "Contoso.Admin"] },
      };
    default:
      return { status: "ready", workspaceLoaded: WORKSPACE_LOADED };
  }
}

const fail: Partial<Record<RequestMethod, string>> = {};
for (const method of (query.get("fail") ?? "").split(",")) {
  const known = SERVER_METHODS.find((m) => m === method);
  if (known) fail[known] = "The Sagaro Rules server stopped responding (it exited with code 3).";
}
const latency: Partial<Record<RequestMethod, number>> = {};
for (const method of (query.get("slow") ?? "").split(",")) {
  const known = SERVER_METHODS.find((m) => m === method);
  if (known) latency[known] = 60_000;
}

const theme = query.get("theme") === "light" ? "light" : "dark";
const initial: Partial<InitialState> = {
  view: view(),
  theme,
  server: server(),
  projects: PROJECTS,
  workspaceRoot: ROOT,
};
const store = query.get("store") !== "off";
const host = createMockHost({
  initial,
  store,
  latencyMs: Number(query.get("latency") ?? 150),
  latency,
  fail,
  log: true,
  ...(query.get("empty") ? { suggestions: [] } : {}),
});

const root = document.getElementById("app") ?? document.body;
void start(host, root);
