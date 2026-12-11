import { fireEvent, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { SUGGESTIONS } from "../dev/fixtures";
import { advance, axeViolations, renderWithHost, setTheme, THEMES } from "../test/harness";
import { DiscoveryPanel } from "./DiscoveryPanel";

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

describe("DiscoveryPanel", () => {
  it("lists suggestions with kind, explanation, count and evidence", async () => {
    const { host } = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
    await advance(20);
    expect(host.requests("discover")).toHaveLength(1);
    expect(screen.getByText("4 suggestions")).toBeTruthy();
    const item = screen.getByRole("listitem", { name: "Use IsBlank() instead of string.IsNullOrWhiteSpace" });
    expect(within(item).getByText("Unused wrapper")).toBeTruthy();
    expect(within(item).getByText("7 places")).toBeTruthy();
    expect(within(item).getByText(/only wraps string\.IsNullOrWhiteSpace/)).toBeTruthy();

    fireEvent.click(within(item).getByRole("button", { name: /^OrderService\.cs:9:\d+$/ }));
    expect(host.posted.at(-1)).toMatchObject({
      type: "notification",
      method: "openLocation",
      params: { path: "C:/src/contoso/Contoso.Orders/OrderService.cs", range: { start: { line: 8 } } },
    });
  });

  it("tells two places on the same line apart by their column", async () => {
    const path = "C:/src/contoso/Contoso.Orders/Error.cs";
    const at = (character: number) => ({
      path,
      range: { start: { line: 13, character }, end: { line: 13, character: character + 10 } },
    });
    const base = SUGGESTIONS[0];
    if (!base) throw new Error("fixture missing");
    const suggestion = { ...base, count: 2, evidence: [at(12), at(30)] };
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, { suggestions: [suggestion] });
    await advance(20);
    const item = screen.getByRole("listitem", { name: base.title });
    expect(within(item).getByRole("button", { name: "Error.cs:14:13" })).toBeTruthy();
    expect(within(item).getByRole("button", { name: "Error.cs:14:31" })).toBeTruthy();
  });

  it("dismisses with a reason, calls the server and removes the row", async () => {
    const { host } = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
    await advance(20);
    const item = screen.getByRole("listitem", { name: "Use DateTime.UtcNow, not DateTime.Now" });
    fireEvent.click(within(item).getByRole("button", { name: "Dismiss" }));
    const reason = within(item).getByLabelText("Reason (optional)");
    expect(document.activeElement).toBe(reason);
    fireEvent.input(reason, { target: { value: "Local time is fine here" } });
    fireEvent.click(within(item).getByRole("button", { name: "Dismiss suggestion" }));
    await advance(20);
    expect(host.requests("dismissSuggestion")[0]?.params).toEqual({
      id: "inconsistency:System.DateTime.Now",
      reason: "Local time is fine here",
    });
    await advance(200);
    expect(screen.queryByRole("listitem", { name: "Use DateTime.UtcNow, not DateTime.Now" })).toBeNull();
    expect(screen.getByText("3 suggestions")).toBeTruthy();
    expect(screen.getByText("Dismissed “Use DateTime.UtcNow, not DateTime.Now”.")).toBeTruthy();
  });

  it("moves between suggestions with J / K, but not while a dismissal is open", async () => {
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
    await advance(20);
    const items = screen.getAllByRole("listitem").filter((li) => li.classList.contains("suggestion"));
    const first = items[0] as HTMLElement;
    const second = items[1] as HTMLElement;
    fireEvent.keyDown(document.body, { key: "j" });
    expect(document.activeElement).toBe(first.querySelector(".g-entity"));
    fireEvent.keyDown(document.activeElement as Element, { key: "j" });
    expect(document.activeElement).toBe(second.querySelector(".g-entity"));

    fireEvent.click(within(second).getByRole("button", { name: "Dismiss" }));
    const confirm = within(second).getByRole("button", { name: "Dismiss suggestion" });
    confirm.focus();
    expect(fireEvent.keyDown(confirm, { key: "k" })).toBe(true);
    expect(document.activeElement).toBe(confirm);
  });

  it("cancels a dismissal with Escape", async () => {
    const { host } = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
    await advance(20);
    const item = screen.getByRole("listitem", { name: "Don't new up HttpClient" });
    fireEvent.click(within(item).getByRole("button", { name: "Dismiss" }));
    fireEvent.keyDown(within(item).getByLabelText("Reason (optional)"), { key: "Escape" });
    expect(within(item).queryByLabelText("Reason (optional)")).toBeNull();
    expect(host.requests("dismissSuggestion")).toHaveLength(0);
  });

  it("keeps the row and says why when dismissing fails", async () => {
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, {
      fail: { dismissSuggestion: "Couldn't write .sagaro/dismissed.yaml." },
    });
    await advance(20);
    const item = screen.getByRole("listitem", { name: "Don't new up HttpClient" });
    fireEvent.click(within(item).getByRole("button", { name: "Dismiss" }));
    fireEvent.click(within(item).getByRole("button", { name: "Dismiss suggestion" }));
    await advance(20);
    expect(within(item).getByRole("alert").textContent).toContain("Couldn't write .sagaro/dismissed.yaml.");
  });

  it("hands the suggestion to Create rule…", async () => {
    const onCreateRule = vi.fn();
    renderWithHost(<DiscoveryPanel onCreateRule={onCreateRule} />);
    await advance(20);
    const item = screen.getByRole("listitem", { name: "Don't new up HttpClient" });
    fireEvent.click(within(item).getByRole("button", { name: "Create rule…" }));
    expect(onCreateRule).toHaveBeenCalledWith(expect.objectContaining({ id: "knownFootgun:new-HttpClient" }));
  });

  it("filters by kind", async () => {
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
    await advance(20);
    fireEvent.change(screen.getByLabelText("Kind"), { target: { value: "layerLeak" } });
    expect(screen.getAllByRole("heading", { level: 2 }).map((h) => h.textContent)).toEqual([
      "Keep EF Core out of Contoso.Domain",
    ]);
  });

  it("shows the empty state", async () => {
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, { suggestions: [] });
    await advance(20);
    expect(screen.getByText("No suggestions.")).toBeTruthy();
    expect(screen.getByText("Your codebase is consistent with its rules.")).toBeTruthy();
  });

  it("shows a loading indicator for slow discovery", async () => {
    renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, { latencyMs: 2000 });
    await advance(200);
    expect(screen.queryByRole("progressbar")).toBeNull();
    await advance(200);
    expect(screen.getByRole("progressbar", { name: "Looking for rules in the codebase…" })).toBeTruthy();
  });

  it("shows the error and retries", async () => {
    const { host } = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, {
      fail: { discover: "The server stopped." },
    });
    await advance(20);
    expect(screen.getByRole("alert").textContent).toContain("Couldn't look for suggestions.");
    host.configure({ fail: {} });
    fireEvent.click(screen.getByRole("button", { name: "Retry discovery" }));
    await advance(20);
    expect(host.requests("discover")).toHaveLength(2);
    expect(screen.getByText("4 suggestions")).toBeTruthy();
  });

  for (const theme of THEMES) {
    it(`has no axe violations: list, dismiss form, empty and error (${theme})`, async () => {
      setTheme(theme);
      const list = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />);
      await advance(20);
      const item = screen.getByRole("listitem", { name: "Don't new up HttpClient" });
      fireEvent.click(within(item).getByRole("button", { name: "Dismiss" }));
      const empty = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, { suggestions: [] });
      const failed = renderWithHost(<DiscoveryPanel onCreateRule={vi.fn()} />, {
        fail: { discover: "Nope." },
      });
      await advance(20);
      for (const r of [list, empty, failed]) expect(await axeViolations(r.container)).toEqual([]);
    });
  }
});
