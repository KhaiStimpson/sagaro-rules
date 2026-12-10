import { fireEvent, screen, within } from "@testing-library/preact";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { RuleEditorView } from "../bridge/messages";
import {
  advance,
  axeViolations,
  renderWithHost,
  STORE_CAPABILITIES,
  setTheme,
  THEMES,
} from "../test/harness";
import { RuleEditor } from "./RuleEditor";
import { formFromDraft } from "./ruleForm";

const CREATE: RuleEditorView = { view: "ruleEditor", mode: "create" };

function type(label: string | RegExp, value: string) {
  fireEvent.input(screen.getByLabelText(label), { target: { value } });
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
    const { host } = renderWithHost(<RuleEditor view={CREATE} />, { latencyMs: 1000 });
    type("Match pattern", "System.DateTime.Now");
    await advance(300);
    const first = host.requests("previewMatches")[0];
    expect(first).toBeDefined();
    type("Match pattern", "new System.Net.Http.HttpClient()");
    await advance(1);
    expect(host.posted).toContainEqual({ type: "cancel", id: first?.id });
    await advance(1300);
    expect(screen.getByText("Matches 2 places in 2 files in 2 projects.")).toBeTruthy();
  });

  it("shows how many places, files and projects match", async () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "string.IsNullOrWhiteSpace($value:string$)");
    await advance(300);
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
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "System.DateTime.Now");
    await advance(300);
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

  it("shows the server's parse errors inline", async () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "string.IsNullOrWhiteSpace($value");
    await advance(300);
    expect(screen.getByText("The pattern has a problem.")).toBeTruthy();
    const problems = screen.getByRole("list", { name: "Pattern problems" });
    expect(within(problems).getByText(/A placeholder isn't closed/)).toBeTruthy();
  });

  it("says when the server truncated the results", async () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    type("Match pattern", "$x$.ToString()");
    await advance(300);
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
    renderWithHost(<RuleEditor view={CREATE} />, { fail: { previewMatches: "Server exited." } });
    type("Match pattern", "System.DateTime.Now");
    await advance(300);
    expect(screen.getByRole("alert").textContent).toContain("Couldn't preview the pattern.");
    expect(screen.getByText("Server exited.")).toBeTruthy();
  });
});

describe("RuleEditor inference", () => {
  it("infers a rule from before and after and fills the fields", async () => {
    const { host } = renderWithHost(<RuleEditor view={CREATE} />);
    type("Before", "string.IsNullOrWhiteSpace(customer.Name)");
    type("After", "customer.Name.IsBlank()");
    await advance(300);
    expect(host.requests("inferRule")).toHaveLength(1);
    expect(screen.getByText("Inferred rule")).toBeTruthy();
    const placeholders = screen.getByRole("list", { name: "Placeholders and where they came from" });
    expect(within(placeholders).getByText("customer.Name")).toBeTruthy();
    expect(within(placeholders).getByText(/Before column 27; after column 1/)).toBeTruthy();

    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
    expect(screen.getByLabelText<HTMLTextAreaElement>("Match pattern").value).toBe(
      "string.IsNullOrWhiteSpace($value:string$)",
    );
    expect(screen.getByLabelText<HTMLTextAreaElement>("Replace with…").value).toBe("$value$.IsBlank()");
  });

  it("starts from a seeded example (Create Rule from Selection) and sends its context", async () => {
    const context = { path: "C:/src/OrderService.cs", position: { line: 4, character: 8 } };
    const { host } = renderWithHost(
      <RuleEditor
        view={{ ...CREATE, example: { before: "string.IsNullOrWhiteSpace(customer.Name)", context } }}
      />,
    );
    expect(screen.getByLabelText<HTMLTextAreaElement>("Before").value).toBe(
      "string.IsNullOrWhiteSpace(customer.Name)",
    );
    expect(document.activeElement).toBe(screen.getByLabelText("After"));
    type("After", "customer.Name.IsBlank()");
    await advance(300);
    expect(host.requests("inferRule")[0]?.params).toMatchObject({ context });

    type("Before", "string.IsNullOrEmpty(customer.Name)");
    await advance(300);
    expect(host.requests("inferRule").at(-1)?.params).not.toHaveProperty("context");
  });

  const BAN_RULE: RuleEditorView = {
    ...CREATE,
    draft: {
      title: "Don't use string.IsNullOrWhiteSpace(...)",
      message: "string.IsNullOrWhiteSpace(...) is not allowed here",
      match: "string.IsNullOrWhiteSpace($value:string$)",
    },
  };

  async function useInferredRule() {
    type("Before", "string.IsNullOrWhiteSpace(customer.Name)");
    type("After", "customer.Name.IsBlank()");
    await advance(300);
    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
  }

  it("replaces the generated title and message with the inferred ones", async () => {
    renderWithHost(<RuleEditor view={BAN_RULE} />);
    await useInferredRule();
    expect(screen.getByLabelText<HTMLInputElement>("Title").value).toBe(
      "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)",
    );
    expect(screen.getByLabelText<HTMLInputElement>("Message").value).toBe(
      "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)",
    );
  });

  it("keeps a title and message the user typed when using the inferred rule", async () => {
    renderWithHost(<RuleEditor view={BAN_RULE} />);
    type("Title", "Prefer IsBlank");
    type("Message", "Call IsBlank() on $value$");
    await useInferredRule();
    expect(screen.getByLabelText<HTMLInputElement>("Title").value).toBe("Prefer IsBlank");
    expect(screen.getByLabelText<HTMLInputElement>("Message").value).toBe("Call IsBlank() on $value$");
  });

  it("keeps only the field the user typed in", async () => {
    renderWithHost(<RuleEditor view={BAN_RULE} />);
    type("Title", "Prefer IsBlank");
    await useInferredRule();
    expect(screen.getByLabelText<HTMLInputElement>("Title").value).toBe("Prefer IsBlank");
    expect(screen.getByLabelText<HTMLInputElement>("Message").value).toBe(
      "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)",
    );
  });

  it("treats a restored title that differs from the draft as the user's own", async () => {
    const savedForm = { ...formFromDraft(BAN_RULE.draft), title: "Prefer IsBlank" };
    renderWithHost(<RuleEditor view={BAN_RULE} savedForm={savedForm} />);
    await useInferredRule();
    expect(screen.getByLabelText<HTMLInputElement>("Title").value).toBe("Prefer IsBlank");
    expect(screen.getByLabelText<HTMLInputElement>("Message").value).toBe(
      "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)",
    );
  });

  it("offers ambiguities as choices and uses the chosen one", async () => {
    renderWithHost(<RuleEditor view={CREATE} />);
    type("Before", "Math.Max(order.Total, order.Total)");
    type("After", "Clamp(order.Total)");
    await advance(300);
    const group = screen.getByRole("group", { name: /order\.Total appears 2 times/ });
    fireEvent.click(within(group).getByRole("radio", { name: /No, only the first/ }));
    fireEvent.click(screen.getByRole("button", { name: "Use this rule" }));
    expect(screen.getByLabelText<HTMLTextAreaElement>("Match pattern").value).toBe(
      "Math.Max($value$, order.Total)",
    );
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
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(20);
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
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(20);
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
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(20);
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
    fireEvent.click(screen.getByRole("button", { name: "Create rule" }));
    await advance(20);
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

describe("RuleEditor accessibility", () => {
  for (const theme of THEMES) {
    it(`has no axe violations with the store layers (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderWithHost(<RuleEditor view={CREATE} />, {
        capabilities: STORE_CAPABILITIES,
      });
      fireEvent.click(screen.getByRole("radio", { name: "This project" }));
      expect(await axeViolations(container)).toEqual([]);
    });
  }

  for (const theme of THEMES) {
    it(`has no axe violations with results and inference (${theme})`, async () => {
      setTheme(theme);
      const { container } = renderWithHost(<RuleEditor view={CREATE} />);
      type("Match pattern", "string.IsNullOrWhiteSpace($value:string$)");
      type("Replace with…", "$value$.IsBlank()");
      type("Before", "Math.Max(order.Total, order.Total)");
      type("After", "Clamp(order.Total)");
      await advance(300);
      expect(screen.getByText("Inferred rule")).toBeTruthy();
      expect(await axeViolations(container)).toEqual([]);
    });
  }
});
