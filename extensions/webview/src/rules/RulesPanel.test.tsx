import { act, fireEvent, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { RULES, STORE } from "../dev/fixtures";
import type { RenderOptions } from "../test/harness";
import { advance, renderWithHost } from "../test/harness";
import { RulesPanel } from "./RulesPanel";

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

/** Renders the panel and waits for its list. */
async function renderPanel(options: RenderOptions = {}, focus?: string) {
  const onCreateRule = vi.fn();
  const onEditRule = vi.fn();
  const rendered = renderWithHost(
    <RulesPanel focus={focus} onCreateRule={onCreateRule} onEditRule={onEditRule} />,
    options,
  );
  await advance(20);
  return { ...rendered, onCreateRule, onEditRule };
}

const item = (id: string) => screen.getByRole("listitem", { name: new RegExp(`^${id} `) });

describe("RulesPanel", () => {
  it("lists every rule with its severity, layer and status", async () => {
    await renderPanel();
    expect(screen.getByText("9 rules, 2 from rule packs, 4 from your store")).toBeTruthy();
    const store = item("SR4001");
    expect(within(store).getByText("Warning")).toBeTruthy();
    // Plain text, not a badge.
    expect(within(store).getByText("Store: this repo").className).toBe("rule-layer");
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
    const { host } = await renderPanel();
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
    const { host } = await renderPanel();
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
    await renderPanel();
    fireEvent.change(screen.getByLabelText("Layer"), { target: { value: "global" } });
    const list = screen.getByRole("list", { name: "Rules" });
    expect(
      within(list)
        .getAllByRole("listitem")
        .map((li) => li.querySelector(".rule-id")?.textContent),
    ).toEqual(["SR4002", "SR4003"]);
  });

  it("lists again when the rules change on disk", async () => {
    const { host } = await renderPanel();
    expect(host.requests("listRules")).toHaveLength(1);
    host.configure({ rules: RULES.slice(0, 1) });
    act(() => host.emit("sagaro/rulesChanged", { paths: [RULES[0]?.path ?? ""] }));
    await advance(20);
    expect(host.requests("listRules")).toHaveLength(2);
    expect(screen.getByText("1 rule")).toBeTruthy();
  });

  it("selects the rule it was opened for", async () => {
    await renderPanel({}, "sr4003");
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
      await renderPanel();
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
      await renderPanel();
      press("k", document.body);
      expect(document.activeElement).toBe(screen.getByRole("button", { name: "SR5002-on.yaml" }));
      expect(press("j")).toBe(true);
      expect(document.activeElement).toBe(screen.getByRole("button", { name: "SR5002-on.yaml" }));
    });

    it("ignores J / K in the layer filter and with a modifier", async () => {
      await renderPanel();
      const select = screen.getByLabelText("Layer");
      select.focus();
      expect(press("j", select)).toBe(true);
      expect(document.activeElement).toBe(select);
      expect(fireEvent.keyDown(document.body, { key: "j", ctrlKey: true })).toBe(true);
      expect(document.activeElement).toBe(select);
    });
  });

  it("names a rule's pack, offers to override it, and leaves a file that only switches one on to the text editor", async () => {
    const { onEditRule } = await renderPanel();
    const pack = item("SR5001");

    expect(within(pack).getByText("Rule pack: Contoso.Rules")).toBeTruthy();
    fireEvent.click(within(pack).getByRole("button", { name: "Override" }));
    expect(onEditRule).toHaveBeenCalledWith(RULES[6]);

    const switches = screen.getByText("SR5002-on.yaml").closest("li") as HTMLElement;
    expect(switches.textContent).toContain("Switches on SR5002-no-console-writeline.yaml");
    expect(within(switches).queryByRole("button", { name: "Edit" })).toBeNull();
  });

  it("hands New rule and Edit to the app", async () => {
    const { onCreateRule, onEditRule } = await renderPanel();
    fireEvent.click(screen.getByRole("button", { name: "New rule…" }));
    expect(onCreateRule).toHaveBeenCalledOnce();
    fireEvent.click(within(item("SR4004")).getByRole("button", { name: "Edit" }));
    expect(onEditRule).toHaveBeenCalledWith(RULES[5]);
  });

  it("shows only repo and project rules from a v1 server", async () => {
    await renderPanel({ store: false });
    expect(screen.getByText("3 rules")).toBeTruthy();
    expect(screen.queryByText(/Store:/)).toBeNull();
  });

  it("says what to do when there are no rules", async () => {
    await renderPanel({ rules: [] });
    expect(screen.getByText("No rules yet.")).toBeTruthy();
  });

  it("offers a retry when listing fails", async () => {
    const { host } = await renderPanel({ fail: { listRules: "The server stopped." } });
    expect(screen.getByRole("alert").textContent).toContain("Couldn't list the rules.");
    host.configure({ fail: {} });
    fireEvent.click(screen.getByRole("button", { name: "Retry" }));
    await advance(20);
    expect(screen.getByText("9 rules, 2 from rule packs, 4 from your store")).toBeTruthy();
  });
});
