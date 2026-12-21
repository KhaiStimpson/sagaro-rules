import { act, fireEvent, render, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { HostClient } from "../bridge/client";
import type { InitialState } from "../bridge/messages";
import { PROJECTS, ROOT, RULES, WORKSPACE_LOADED } from "../dev/fixtures";
import type { MockHostOptions } from "../dev/mockHost";
import { createMockHost, defaultInitialState } from "../dev/mockHost";
import { advance, axeViolations, setTheme, THEMES } from "../test/harness";
import { App } from "./App";
import { HostContext } from "./hostContext";
import { start } from "./start";

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

function renderApp(initial: Partial<InitialState> = {}, options: MockHostOptions = {}) {
  const host = createMockHost({ latencyMs: 10, ...options });
  const client = new HostClient(host);
  const state: InitialState = { ...defaultInitialState(), ...initial };
  const result = render(
    <HostContext.Provider value={{ client, projects: PROJECTS, workspaceRoot: ROOT }}>
      <App client={client} initial={state} />
    </HostContext.Provider>,
  );
  return { ...result, host, client };
}

describe("App", () => {
  it("tells the host it is ready once subscribed", () => {
    const { host } = renderApp();
    expect(host.posted).toContainEqual({ type: "notification", method: "ready", params: null });
  });

  it("opens the editor prefilled from a suggestion and goes back", async () => {
    renderApp({ view: { view: "discovery" } });
    await advance(20);
    const item = screen.getByRole("listitem", { name: "Use IsBlank() instead of string.IsNullOrWhiteSpace" });
    fireEvent.click(within(item).getByRole("button", { name: "Create rule…" }));
    expect(screen.getByRole("heading", { name: "New rule" })).toBeTruthy();
    expect(screen.getByLabelText<HTMLTextAreaElement>("Match pattern").value).toBe(
      "string.IsNullOrWhiteSpace($value:string$)",
    );
    expect(screen.getByLabelText<HTMLTextAreaElement>("Replace with…").value).toBe("$value$.IsBlank()");
    expect(screen.getByLabelText<HTMLTextAreaElement>("Usings").value).toBe("Contoso.Orders.Extensions");
    await advance(300);
    expect(screen.getByText("Matches 7 places in 3 files in 2 projects.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Back to suggestions" }));
    expect(screen.getByRole("heading", { name: "Rule suggestions" })).toBeTruthy();
  });

  it("switches view when the host navigates", () => {
    const { host } = renderApp();
    act(() => host.emit("host/navigate", { view: "discovery" }));
    expect(screen.getByRole("heading", { name: "Rule suggestions" })).toBeTruthy();
  });

  it("saves the draft so a reloaded webview comes back to it", async () => {
    const { host } = renderApp();
    fireEvent.input(screen.getByLabelText("Match pattern"), { target: { value: "System.DateTime.Now" } });
    await advance(500);
    expect(host.loadState()).toMatchObject({
      view: { view: "ruleEditor" },
      form: { match: "System.DateTime.Now" },
    });
  });

  it("restores a saved draft", () => {
    renderApp({
      persisted: {
        view: { view: "ruleEditor", mode: "create" },
        form: { match: "System.DateTime.Now", title: "Kept" },
      },
    });
    expect(screen.getByLabelText<HTMLTextAreaElement>("Match pattern").value).toBe("System.DateTime.Now");
    expect(screen.getByLabelText<HTMLInputElement>("Title").value).toBe("Kept");
  });

  it("saves a rule's require, forbid and enabled after its tab was hidden and shown again", async () => {
    const draft = { id: "SR0007", title: "Off for now", match: "System.DateTime.Now", enabled: false };
    const view = { view: "ruleEditor", mode: "edit", draft } as const;
    const first = renderApp({ view });
    await advance(500);
    const persisted = first.host.loadState();
    first.unmount();

    const { host } = renderApp({ view, persisted });
    fireEvent.click(screen.getByRole("button", { name: "Save rule" }));
    await advance(100);

    const saved = host.posted.find((m) => m.type === "request" && m.method === "createRule");
    expect(saved).toMatchObject({ params: { draft: { id: "SR0007", enabled: false } } });
  });

  it("opens the view the host asks for, not the draft saved for another one", () => {
    renderApp({
      view: { view: "ruleEditor", mode: "create", draft: { match: "System.Console.WriteLine($x$)" } },
      persisted: {
        requested: JSON.stringify({ view: "ruleEditor", mode: "create" }),
        view: { view: "ruleEditor", mode: "create" },
        form: { match: "System.DateTime.Now" },
      },
    });
    expect(screen.getByLabelText<HTMLTextAreaElement>("Match pattern").value).toBe(
      "System.Console.WriteLine($x$)",
    );
  });
});

describe("App with the user store", () => {
  it("offers the store layers the host reports, and follows host/capabilities", () => {
    const { host } = renderApp({ capabilities: { storeLayers: false, layers: ["repo", "project"] } });
    expect(screen.queryByRole("radio", { name: "Global" })).toBeNull();
    act(() =>
      host.emit("host/capabilities", {
        storeLayers: true,
        layers: ["global", "userRepo", "userProject", "repo", "project"],
      }),
    );
    expect(screen.getByRole("radio", { name: "Global" })).toBeTruthy();
    act(() => host.emit("host/capabilities", { storeLayers: false, layers: ["repo", "project"] }));
    expect(screen.queryByRole("radio", { name: "Global" })).toBeNull();
  });

  it("shows the rules view, opens a new rule from it and goes back", async () => {
    renderApp({ view: { view: "rules" } });
    await advance(20);
    expect(screen.getByRole("heading", { name: "Rules" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "New rule…" }));
    expect(screen.getByRole("heading", { name: "New rule" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Back to rules" }));
    await advance(20);
    expect(screen.getByRole("heading", { name: "Rules" })).toBeTruthy();
  });

  it("edits a store rule from the rules view through readRule", async () => {
    const { host } = renderApp({ view: { view: "rules" } });
    await advance(20);
    const item = screen.getByRole("listitem", { name: /^SR4001 / });
    fireEvent.click(within(item).getByRole("button", { name: "Edit" }));
    await advance(20);
    expect(host.requests("readRule")[0]?.params).toEqual({ path: RULES[2]?.path });
    expect(screen.getByRole("heading", { name: "Edit SR4001" })).toBeTruthy();
    expect(screen.getByRole<HTMLInputElement>("radio", { name: "This repo" }).checked).toBe(true);
  });

  it("lists the rules again after a rule is created (the server sends rulesChanged)", async () => {
    const { host } = renderApp({ view: { view: "rules", focus: "SR4002" } });
    await advance(20);
    expect(screen.getByRole("listitem", { name: /^SR4002 / }).getAttribute("aria-current")).toBe("true");
    act(() =>
      host.emit("sagaro/rulesChanged", { paths: ["C:/Users/dev/.sagaro/global/rules/SR4005-x.yaml"] }),
    );
    await advance(20);
    expect(host.requests("listRules")).toHaveLength(2);
  });

  it("restores the rules view and a store layer after a reload", () => {
    renderApp({
      capabilities: { storeLayers: true, layers: ["global", "userRepo", "userProject", "repo", "project"] },
      persisted: { view: { view: "ruleEditor", mode: "create" }, form: { layer: "global", match: "x" } },
    });
    expect(screen.getByRole<HTMLInputElement>("radio", { name: "Global" }).checked).toBe(true);
  });
});

describe("Status strip", () => {
  it("shows progress while the workspace loads, then the loaded summary", async () => {
    const { host } = renderApp({ server: { status: "starting" } });
    expect(screen.getByText("Starting the Sagaro Rules server…")).toBeTruthy();
    act(() =>
      host.emit("sagaro/progress", { stage: "load", message: "Loading Contoso.Orders", done: 1, total: 3 }),
    );
    expect(screen.getByText("Loading Contoso.Orders (1 of 3)")).toBeTruthy();
    await advance(320);
    const bar = screen.getByRole("progressbar", { name: "Loading Contoso.Orders (1 of 3)" });
    expect(bar.getAttribute("aria-valuenow")).toBe("33");
    act(() => host.emit("sagaro/workspaceLoaded", WORKSPACE_LOADED));
    expect(screen.getByText("Workspace loaded: 3 projects, 64 documents in 1.3 s.")).toBeTruthy();
  });

  it("warns about projects that didn't load fully", () => {
    renderApp({
      server: {
        status: "ready",
        workspaceLoaded: { ...WORKSPACE_LOADED, projectsNotLoaded: ["Contoso.Web"] },
      },
    });
    expect(screen.getByText("Warning", { selector: ".g-sev" })).toBeTruthy();
    expect(screen.getByText(/1 project didn't load fully/)).toBeTruthy();
    expect(screen.getByText("dotnet build")).toBeTruthy();
  });

  it("lists the projects that didn't load in a popover reachable by keyboard", () => {
    renderApp({
      server: {
        status: "ready",
        workspaceLoaded: { ...WORKSPACE_LOADED, projectsNotLoaded: ["Contoso.Web", "Contoso.Jobs"] },
      },
    });
    const show = screen.getByRole("button", { name: "Show projects" });
    const list = document.getElementById(show.getAttribute("aria-controls") ?? "") as HTMLElement;
    expect(list.getAttribute("aria-label")).toBe("Projects that didn't load fully");
    expect(list.hidden).toBe(true);
    expect(show.getAttribute("aria-expanded")).toBe("false");
    fireEvent.click(show);
    expect(list.hidden).toBe(false);
    expect(within(list).getByText("Contoso.Jobs")).toBeTruthy();
    expect(show.getAttribute("aria-expanded")).toBe("true");
    fireEvent.keyDown(document.body, { key: "Escape" });
    expect(list.hidden).toBe(true);
    expect(document.activeElement).toBe(show);
    fireEvent.click(show);
    expect(list.hidden).toBe(false);
    act(() => {
      document.body.dispatchEvent(new Event("pointerdown", { bubbles: true }));
    });
    expect(list.hidden).toBe(true);
    expect(document.querySelector("[title]:not(mark)")).toBeNull();
  });

  it("shows a load error with Retry, which restarts the server", async () => {
    const { host } = renderApp();
    act(() => host.emit("sagaro/workspaceLoaded", { ...WORKSPACE_LOADED, error: "MSBuild couldn't load." }));
    expect(screen.getByText("MSBuild couldn't load.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Retry" }));
    await advance(20);
    expect(host.requests("restartServer")).toHaveLength(1);
    await advance(1400);
    expect(screen.getByText(/Workspace loaded/)).toBeTruthy();
  });

  for (const theme of THEMES) {
    it(`has no axe violations while loading (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderApp({
        view: { view: "discovery" },
        server: { status: "loading", progress: { stage: "load", message: "Loading", done: 1, total: 2 } },
      });
      await advance(320);
      expect(screen.getAllByRole("progressbar").length).toBeGreaterThan(0);
      expect(await axeViolations(container)).toEqual([]);
    });

    it(`has no axe violations when the workspace loaded partly (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderApp({
        server: {
          status: "ready",
          workspaceLoaded: { ...WORKSPACE_LOADED, projectsNotLoaded: ["Contoso.Web"] },
        },
      });
      expect(await axeViolations(container)).toEqual([]);
    });

    it(`has no axe violations when the server failed (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderApp({ server: { status: "failed", message: "The server exited." } });
      expect(screen.getByRole("button", { name: "Retry" })).toBeTruthy();
      expect(await axeViolations(container)).toEqual([]);
    });
  }
});

describe("start", () => {
  it("applies the host's theme and renders the requested view", async () => {
    vi.useRealTimers();
    const host = createMockHost({ latencyMs: 0, initial: { theme: "light", view: { view: "discovery" } } });
    const root = document.createElement("div");
    document.body.append(root);
    await act(async () => {
      await start(host, root);
    });
    expect(document.documentElement.dataset["theme"]).toBe("light");
    expect(within(root).getByRole("heading", { name: "Rule suggestions" })).toBeTruthy();
    act(() => host.emit("host/themeChanged", { theme: "dark" }));
    expect(document.documentElement.dataset["theme"]).toBe("dark");
    root.remove();
  });

  it("explains when the host can't give an initial state", async () => {
    vi.useRealTimers();
    const host = createMockHost({ latencyMs: 0, fail: { getInitialState: "No workspace open." } });
    const root = document.createElement("div");
    document.body.append(root);
    await act(async () => {
      await start(host, root);
    });
    expect(within(root).getByRole("alert").textContent).toContain("No workspace open.");
    root.remove();
  });
});
