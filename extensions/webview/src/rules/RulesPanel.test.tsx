import { act, fireEvent, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { RULES, STORE } from "../dev/fixtures";
import { advance, axeViolations, renderWithHost, setTheme, THEMES } from "../test/harness";
import { RulesPanel } from "./RulesPanel";

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

function renderPanel(options: Parameters<typeof renderWithHost>[1] = {}, focus?: string) {
  const onCreateRule = vi.fn();
  const onEditRule = vi.fn();
  const rendered = renderWithHost(
    <RulesPanel focus={focus} onCreateRule={onCreateRule} onEditRule={onEditRule} />,
    options,
  );
  return { ...rendered, onCreateRule, onEditRule };
}

const item = (id: string) => screen.getByRole("listitem", { name: new RegExp(`^${id} `) });

describe("RulesPanel", () => {
  it("lists every rule with its severity, layer and status", async () => {
    renderPanel();
    await advance(20);
    expect(screen.getByText("6 rules, 4 from your store")).toBeTruthy();
    const store = item("SR4001");
    expect(within(store).getByText("Warning")).toBeTruthy();
    expect(within(store).getByText("Store: this repo")).toBeTruthy();
    expect(within(store).getByText(/Runs/).textContent).toContain(
      "Runs in Contoso.Orders, Contoso.Billing, Contoso.Domain",
    );
    expect(within(item("SR4002")).getByText("Store: global")).toBeTruthy();
    expect(within(item("SR4002")).getByText("Info")).toBeTruthy();
    expect(within(item("SR4004")).getByText("Store: this project")).toBeTruthy();
    expect(within(item("SR0002")).getByText("Repo")).toBeTruthy();
    expect(within(item("SR0003")).getByText("Error")).toBeTruthy();
  });

  it("says when a store rule is shadowed by a repo rule, and opens that rule", async () => {
    const { host } = renderPanel();
    await advance(20);
    const shadowed = item("SR4003");
    expect(within(shadowed).getByText("Not running")).toBeTruthy();
    expect(shadowed.textContent).toContain("Shadowed by SR0003-no-new-httpclient.yaml");
    fireEvent.click(within(shadowed).getByRole("button", { name: "SR0003-no-new-httpclient.yaml" }));
    expect(host.posted).toContainEqual({
      type: "notification",
      method: "openLocation",
      params: { path: "C:/src/contoso/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml" },
    });
  });

  it("opens a store rule file that lives outside the workspace", async () => {
    const { host } = renderPanel();
    await advance(20);
    const store = item("SR4001");
    expect(within(store).getByText(`${STORE.home}/repos/${STORE.repoKey}/rules`)).toBeTruthy();
    fireEvent.click(within(store).getByRole("button", { name: "SR4001-use-iclock-now.yaml" }));
    expect(host.posted).toContainEqual({
      type: "notification",
      method: "openLocation",
      params: { path: RULES[2]?.path },
    });
  });

  it("filters by layer", async () => {
    renderPanel();
    await advance(20);
    fireEvent.change(screen.getByLabelText("Layer"), { target: { value: "global" } });
    const list = screen.getByRole("list", { name: "Rules" });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((li) => li.querySelector(".rule-id")?.textContent),
    ).toEqual(["SR4002", "SR4003"]);
  });

  it("lists again when the rules change on disk", async () => {
    const { host } = renderPanel();
    await advance(20);
    expect(host.requests("listRules")).toHaveLength(1);
    host.configure({ rules: RULES.slice(0, 1) });
    act(() => host.emit("sagaro/rulesChanged", { paths: [RULES[0]?.path ?? ""] }));
    await advance(20);
    expect(host.requests("listRules")).toHaveLength(2);
    expect(screen.getByText("1 rule")).toBeTruthy();
  });

  it("selects the rule it was opened for", async () => {
    renderPanel({}, "sr4003");
    await advance(20);
    const focused = item("SR4003");
    expect(focused.getAttribute("aria-current")).toBe("true");
    expect(focused.classList.contains("is-selected")).toBe(true);
    expect(document.activeElement).toBe(focused);
    expect(item("SR4001").classList.contains("is-selected")).toBe(false);
  });

  describe("J / K", () => {
    const fileLink = (id: string) => within(item(id)).getAllByRole("button")[0];
    const press = (key: string, target: Element = document.activeElement ?? document.body) =>
      fireEvent.keyDown(target, { key });

    it("moves focus through the rules' file links, without wrapping", async () => {
      renderPanel();
      await advance(20);
      press("j", document.body);
      expect(document.activeElement).toBe(fileLink("SR0002"));
      expect(document.activeElement?.classList.contains("rule-file")).toBe(true);
      press("j");
      expect(document.activeElement).toBe(fileLink("SR0003"));
      press("k");
      expect(document.activeElement).toBe(fileLink("SR0002"));
      // Nothing before the first: K is not handled and focus stays.
      expect(press("k")).toBe(true);
      expect(document.activeElement).toBe(fileLink("SR0002"));
    });

    it("goes to the last rule with K from outside the list, and stops there", async () => {
      renderPanel();
      await advance(20);
      press("k", document.body);
      expect(document.activeElement).toBe(fileLink("SR4004"));
      expect(press("j")).toBe(true);
      expect(document.activeElement).toBe(fileLink("SR4004"));
    });

    it("ignores J / K in the layer filter and with a modifier", async () => {
      renderPanel();
      await advance(20);
      const select = screen.getByLabelText("Layer");
      select.focus();
      expect(press("j", select)).toBe(true);
      expect(document.activeElement).toBe(select);
      expect(fireEvent.keyDown(document.body, { key: "j", ctrlKey: true })).toBe(true);
      expect(document.activeElement).toBe(select);
    });
  });

  it("shows the layer as plain text, not a badge", async () => {
    renderPanel();
    await advance(20);
    const layer = within(item("SR4001")).getByText("Store: this repo");
    expect(layer.className).toBe("rule-layer");
  });

  it("hands New rule and Edit to the app", async () => {
    const { onCreateRule, onEditRule } = renderPanel();
    await advance(20);
    fireEvent.click(screen.getByRole("button", { name: "New rule…" }));
    expect(onCreateRule).toHaveBeenCalledOnce();
    fireEvent.click(within(item("SR4004")).getByRole("button", { name: "Edit" }));
    expect(onEditRule).toHaveBeenCalledWith(RULES[5]);
  });

  it("shows only repo and project rules from a v1 server", async () => {
    renderPanel({ store: false });
    await advance(20);
    expect(screen.getByText("2 rules")).toBeTruthy();
    expect(screen.queryByText(/Store:/)).toBeNull();
  });

  it("says what to do when there are no rules", async () => {
    renderPanel({ rules: [] });
    await advance(20);
    expect(screen.getByText("No rules yet.")).toBeTruthy();
  });

  it("offers a retry when listing fails", async () => {
    const { host } = renderPanel({ fail: { listRules: "The server stopped." } });
    await advance(20);
    expect(screen.getByRole("alert").textContent).toContain("Couldn't list the rules.");
    host.configure({ fail: {} });
    fireEvent.click(screen.getByRole("button", { name: "Retry" }));
    await advance(20);
    expect(screen.getByText("6 rules, 4 from your store")).toBeTruthy();
  });
});

describe("RulesPanel accessibility", () => {
  for (const theme of THEMES) {
    it(`has no axe violations (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderPanel({}, "SR4003");
      await advance(20);
      expect(screen.getByText("6 rules, 4 from your store")).toBeTruthy();
      expect(await axeViolations(container)).toEqual([]);
    });
  }
});
