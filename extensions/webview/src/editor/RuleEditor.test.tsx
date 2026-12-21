import { fireEvent, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { RuleEditorView } from "../bridge/messages";
import type { RenderOptions } from "../test/harness";
import { advance, fieldValue, renderWithHost, STORE_CAPABILITIES } from "../test/harness";
import { RuleEditor } from "./RuleEditor";
import { formFromDraft } from "./ruleForm";

const CREATE: RuleEditorView = { view: "ruleEditor", mode: "create" };

function type(label: string | RegExp, value: string) {
  fireEvent.input(screen.getByLabelText(label), { target: { value } });
}

/** Types a pattern into a new rule and waits for its preview. */
async function preview(pattern: string, options?: RenderOptions) {
  const rendered = renderWithHost(<RuleEditor view={CREATE} />, options);
  type("Match pattern", pattern);
  await advance(300);
  return rendered;
}

/** Fills in the before and after example and waits for the inferred rule. */
async function infer(before: string, after: string) {
  type("Before", before);
  type("After", after);
  await advance(300);
}

async function createRule() {
  fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
  await advance(20);
}

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

describe("RuleEditor live preview", () => {
  it("debounces previews while the user types", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "S");
    await advance(100);
    type("Match pattern", "System.DateTime");
    await advance(100);
    type("Match pattern", "System.DateTime.Now");
    await advance(100);
    expect(host.requests("previewMatches")).toHaveLength(0);
    await advance(200);
    const requests = host.requests("previewMatches");
    expect(requests).toHaveLength(1);
    expect(requests[0]?.params).toMatchObject({ pattern: "System.DateTime.Now", maxResults: 200 });
  });

  it("cancels the previous preview when the pattern changes", async () => {
    const { host } = await preview("System.DateTime.Now", { latencyMs: 1000 });
    const first = host.requests("previewMatches")[0];
    expect(first).toBeDefined();
    type("Match pattern", "new System.Net.Http.HttpClient()");
    await advance(1);
    expect(host.posted).toContainEqual({ type: "cancel", id: first?.id });
    await advance(1300);
    expect(screen.getByText("Matches 2 places in 2 files in 2 projects.")).toBeTruthy();
  });

  it("shows how many places, files and projects match", async () => {
    await preview("string.IsNullOrWhiteSpace($value:string$)");
    expect(screen.getByText("Matches 7 places in 3 files in 2 projects.")).toBeTruthy();
    expect(screen.getByText("OrderService.cs")).toBeTruthy();
  });

  it("sends the replacement and shows before → after", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "string.IsNullOrWhiteSpace($value:string$)");
    type("Replace with…", "$value$.IsBlank()");
    await advance(300);
    expect(host.requests("previewMatches").at(-1)?.params).toMatchObject({ replace: "$value$.IsBlank()" });
    expect(screen.getByText("customerName.IsBlank()")).toBeTruthy();
  });

  it("posts openLocation when a match is clicked", async () => {
    const { host } = await preview("System.DateTime.Now");
    fireEvent.click(screen.getByRole("button", { name: /Open ReminderJob\.cs line 13/ }));
    expect(host.posted).toContainEqual({
      type: "notification",
      method: "openLocation",
      params: {
        path: "C:/src/contoso/Contoso.Billing/ReminderJob.cs",
        range: { start: { line: 12, character: 28 }, end: { line: 12, character: 40 } },
      },
    });
  });

  it("puts the server's error on the field it is about", async () => {
    const message = "'My App' is not a namespace.";
    await preview("System.DateTime.Now", {
      fail: {
        createRule: { message: "The rule has errors.", data: { errors: [{ field: "usings", message }] } },
      },
    });
    type("Title", "Use the clock");
    await createRule();
    const usings = screen.getByLabelText("Usings");
    expect(usings.getAttribute("aria-invalid")).toBe("true");
    expect(document.getElementById(`${usings.id}-err`)?.textContent).toContain(message);
  });

  it("shows the server's parse errors inline", async () => {
    await preview("string.IsNullOrWhiteSpace($value");
    expect(screen.getByText("The pattern has a problem.")).toBeTruthy();
    const problems = screen.getByRole("list", { name: "Pattern problems" });
    expect(within(problems).getByText(/A placeholder isn't closed/)).toBeTruthy();
  });

  it("says when the server truncated the results", async () => {
    await preview("$x$.ToString()");
    expect(screen.getByText(/Showing the first 200 matches of 240/)).toBeTruthy();
  });

  it("shows the loading indicator only after 300 ms, then for at least 400 ms", async () => {
    // Request starts at 250 ms (debounce) and its response lands at 750 ms.
    renderWithHost(<RuleEditor view={CREATE} />, { latencyMs: 500 });
    type("Match pattern", "System.DateTime.Now");
    await advance(540); // 290 ms into the request: under loading-delay
    expect(screen.queryByRole("progressbar")).toBeNull();
    await advance(110); // 400 ms in: past loading-delay, still waiting
    expect(screen.getByRole("progressbar", { name: "Finding matches…" })).toBeTruthy();
    await advance(110); // the result is in, but loading-min keeps the indicator up
    expect(screen.getByText("Matches 4 places in 3 files in 2 projects.")).toBeTruthy();
    expect(screen.queryByRole("progressbar")).toBeTruthy();
    await advance(400);
    expect(screen.queryByRole("progressbar")).toBeNull();
  });

  it("shows an error when the preview request fails", async () => {
    await preview("System.DateTime.Now", { fail: { previewMatches: "Server exited." } });
    expect(screen.getByRole("alert").textContent).toContain("Couldn't preview the pattern.");
    expect(screen.getByText("Server exited.")).toBeTruthy();
  });
});

describe("RuleEditor inference", () => {
  it("infers a rule from before and after and fills the fields", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    await infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");
    expect(host.requests("inferRule")).toHaveLength(1);
    expect(screen.getByText("Inferred rule")).toBeTruthy();
    const placeholders = screen.getByRole("list", { name: "Placeholders and where they came from" });
    expect(within(placeholders).getByText("customer.Name")).toBeTruthy();
    expect(within(placeholders).getByText(/Before column 27; after column 1/)).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
    expect(fieldValue("Match pattern")).toBe("string.IsNullOrWhiteSpace($value:string$)");
    expect(fieldValue("Replace with…")).toBe("$value$.IsBlank()");
  });

  it("starts from a seeded example (Create Rule from Selection) and sends its context", async () => {
    const context = { path: "C:/src/OrderService.cs", position: { line: 4, character: 8 } };
    const { host } = renderWithHost(
      <RuleEditor
        view={{ ...CREATE, example: { before: "string.IsNullOrWhiteSpace(customer.Name)", context } }}
      />,
    );
    expect(fieldValue("Before")).toBe("string.IsNullOrWhiteSpace(customer.Name)");
    expect(document.activeElement).toBe(screen.getByLabelText("After"));
    type("After", "customer.Name.IsBlank()");
    await advance(300);
    expect(host.requests("inferRule")[0]?.params).toMatchObject({ context });

    type("Before", "string.IsNullOrEmpty(customer.Name)");
    await advance(300);
    expect(host.requests("inferRule").at(-1)?.params).not.toHaveProperty("context");
  });

  const BAN_DRAFT = {
    title: "Don't use string.IsNullOrWhiteSpace(...)",
    message: "string.IsNullOrWhiteSpace(...) is not allowed here",
    match: "string.IsNullOrWhiteSpace($value:string$)",
  };
  const BAN_FORM = formFromDraft(BAN_DRAFT);
  const INFERRED = "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)";
  const OWN_TITLE = "Prefer IsBlank";
  const OWN_MESSAGE = "Call IsBlank() on $value$";

  it.each([
    { user: "typed nothing", saved: undefined, typed: {}, title: INFERRED, message: INFERRED },
    {
      user: "typed both",
      saved: undefined,
      typed: { Title: OWN_TITLE, Message: OWN_MESSAGE },
      title: OWN_TITLE,
      message: OWN_MESSAGE,
    },
    {
      user: "typed only a title",
      saved: undefined,
      typed: { Title: OWN_TITLE },
      title: OWN_TITLE,
      message: INFERRED,
    },
    {
      user: "typed a title before the page was restored",
      saved: { ...BAN_FORM, title: OWN_TITLE },
      typed: {},
      title: OWN_TITLE,
      message: INFERRED,
    },
  ])("replaces only the generated title and message when the user $user", async (row) => {
    renderWithHost(<RuleEditor view={{ ...CREATE, draft: BAN_DRAFT }} savedForm={row.saved} />);
    for (const [label, value] of Object.entries(row.typed)) type(label, value);
    await infer("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()");
    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
    expect(fieldValue("Title")).toBe(row.title);
    expect(fieldValue("Message")).toBe(row.message);
  });

  it("offers ambiguities as choices and uses the chosen one", async () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    await infer("Math.Max(order.Total, order.Total)", "Clamp(order.Total)");
    const group = screen.getByRole("group", { name: /order\.Total appears 2 times/ });
    fireEvent.click(within(group).getByRole("radio", { name: /No, only the first/ }));
    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
    expect(fieldValue("Match pattern")).toBe("Math.Max($value$, order.Total)");
  });
});

describe("RuleEditor saving", () => {
  it("creates the rule on the chosen layer and then edits it", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "System.DateTime.Now");
    type("Title", "Don't use DateTime.Now");
    fireEvent.click(screen.getByRole("button", { name: "One project" }));
    fireEvent.change(screen.getByLabelText("Project"), {
      target: { value: "C:/src/contoso/Contoso.Billing/Contoso.Billing.csproj" },
    });
    await createRule();
    expect(host.requests("createRule")[0]?.params).toEqual({
      draft: { severity: "warning", title: "Don't use DateTime.Now", match: "System.DateTime.Now" },
      layer: "project",
      projectPath: "C:/src/contoso/Contoso.Billing/Contoso.Billing.csproj",
    });
    expect(screen.getByText(/Created/)).toBeTruthy();
    expect(screen.getByRole("heading", { name: "Edit SR0004" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Save rule" })).toBeTruthy();
  });

  it("asks for a pattern before creating and focuses the field", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(1);
    expect(host.requests("createRule")).toHaveLength(0);
    expect(screen.getByText(/Enter a pattern to match/)).toBeTruthy();
    expect(document.activeElement).toBe(screen.getByLabelText("Match pattern"));
  });

  it("keeps the id read-only when editing", () => {
    renderWithHost(
      <RuleEditor
        view={{ view: "ruleEditor", mode: "edit", draft: { id: "SR0002", match: "System.DateTime.Now" } }}
      />,
    );
    expect(screen.getByLabelText<HTMLInputElement>("Id").readOnly).toBe(true);
    expect(screen.getByRole("button", { name: "Save rule" })).toBeTruthy();
  });

  it("shows server problems on the fields and a callout", async () => {
    renderWithHost(<RuleEditor view={CREATE} />, { fail: { createRule: "SR0002 already exists." } });
    type("Match pattern", "System.DateTime.Now");
    await createRule();
    expect(screen.getByRole("alert").textContent).toContain("Couldn't create the rule.");
    expect(screen.getByText("SR0002 already exists.")).toBeTruthy();
  });
});

describe("RuleEditor layers", () => {
  const BILLING = "C:/src/contoso/Contoso.Billing/Contoso.Billing.csproj";

  it("offers only repo and project against a v1 server", () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    expect(screen.queryAllByRole("radio")).toHaveLength(0);
    expect(screen.getByRole("button", { name: "Whole repo" }).getAttribute("aria-pressed")).toBe("true");
    expect(screen.getByRole("button", { name: "One project" })).toBeTruthy();
  });

  it("offers every layer with a hint when the server has the user store, repo first", () => {
    renderWithHost(<RuleEditor view={CREATE} />, { capabilities: STORE_CAPABILITIES });
    const radios = screen.getAllByRole<HTMLInputElement>("radio");
    expect(radios.map((r) => r.labels?.[0]?.textContent)).toEqual([
      "Repo",
      "Project",
      "This repo",
      "This project",
      "Global",
    ]);
    expect(screen.getByRole<HTMLInputElement>("radio", { name: "Repo" }).checked).toBe(true);
    const global = screen.getByRole("radio", { name: "Global" });
    expect(document.getElementById(global.getAttribute("aria-describedby") ?? "")?.textContent).toBe(
      "Your store, every repo",
    );
    expect(screen.getByText("Rule file in .sagaro/rules")).toBeTruthy();
  });

  it("creates a user project rule with its project", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />, { capabilities: STORE_CAPABILITIES });
    type("Match pattern", "System.DateTime.Now");
    fireEvent.click(screen.getByRole("radio", { name: "This project" }));
    expect(screen.getByText("Rule file in your store (~/.sagaro)")).toBeTruthy();
    fireEvent.change(screen.getByRole("combobox", { name: "Project" }), { target: { value: BILLING } });
    await createRule();
    expect(host.requests("createRule")[0]?.params).toMatchObject({
      layer: "userProject",
      projectPath: BILLING,
    });
    expect(screen.getByRole("heading", { name: "Edit SR4005" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "SR4005-sr4005.yaml" })).toBeTruthy();
  });

  it("creates a global rule without a project, and the preview runs over every project", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />, { capabilities: STORE_CAPABILITIES });
    fireEvent.click(screen.getByRole("radio", { name: "Project" }));
    fireEvent.click(screen.getByRole("radio", { name: "Global" }));
    expect(screen.queryByRole("combobox", { name: "Project" })).toBeNull();
    type("Match pattern", "System.DateTime.Now");
    await advance(300);
    expect(host.requests("previewMatches").at(-1)?.params).not.toHaveProperty("projects");
    await createRule();
    expect(host.requests("createRule")[0]?.params).toMatchObject({ layer: "global", projectPath: null });
  });

  it("keeps an edited store rule on its layer", () => {
    renderWithHost(
      <RuleEditor
        view={{
          view: "ruleEditor",
          mode: "edit",
          layer: "userRepo",
          draft: { id: "SR4001", match: "System.DateTime.UtcNow" },
          rulePath: "C:/Users/dev/.sagaro/repos/github.com/contoso/orders/rules/SR4001-use-iclock-now.yaml",
        }}
      />,
      { capabilities: STORE_CAPABILITIES },
    );
    expect(screen.getByRole<HTMLInputElement>("radio", { name: "This repo" }).checked).toBe(true);
    expect(screen.getByText("SR4001-use-iclock-now.yaml")).toBeTruthy();
  });

  it("asks for a project before creating a user project rule without one", async () => {
    const { host } = renderWithHost(
      <RuleEditor view={{ ...CREATE, layer: "userProject", projectPath: null, draft: { match: "x" } }} />,
      { capabilities: STORE_CAPABILITIES },
    );
    fireEvent.change(screen.getByRole("combobox", { name: "Project" }), { target: { value: "" } });
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(1);
    expect(host.requests("createRule")).toHaveLength(0);
    expect(screen.getByText("Choose the project the rule is for.")).toBeTruthy();
  });
});
