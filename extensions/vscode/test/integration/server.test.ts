import * as assert from "node:assert/strict";
import { readdirSync, statSync, unlinkSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import * as vscode from "vscode";
import type { SagaroRulesApi } from "../../src/extension";
import type {
  CreateRuleResult,
  ListProjectsResult,
  ListRulesResult,
  PreviewMatchesResult,
  ReadRuleResult,
} from "../../src/protocol";

const EXTENSION_ID = "sagaro.sagaro-rules";
/** Rule files this suite writes carry this in their name; run-integration.mjs deletes leftovers. */
const TEST_SLUG = "sagaro-integration-test";

function samples(): string {
  const folder = vscode.workspace.workspaceFolders?.[0];
  assert.ok(folder, "no workspace folder open");
  return folder.uri.fsPath;
}

async function api(): Promise<SagaroRulesApi> {
  const extension = vscode.extensions.getExtension<SagaroRulesApi>(EXTENSION_ID);
  assert.ok(extension, `${EXTENSION_ID} isn't loaded`);
  return extension.activate();
}

function mtime(path: string): number {
  return statSync(path).mtimeMs;
}

async function waitUntil(check: () => boolean, timeoutMs: number): Promise<boolean> {
  const started = Date.now();
  while (Date.now() - started < timeoutMs) {
    if (check()) return true;
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
  return check();
}

function removeTestRules(): void {
  for (const dir of [
    join(samples(), ".sagaro", "rules"),
    join(samples(), "Contoso.Orders", ".sagaro", "rules"),
  ]) {
    for (const name of readdirSync(dir)) if (name.includes(TEST_SLUG)) unlinkSync(join(dir, name));
  }
}

describe("Sagaro Rules in VS Code (samples/)", () => {
  after(removeTestRules);

  it("is the only extension running besides built-ins", () => {
    const others = vscode.extensions.all.filter((e) => !e.packageJSON.isBuiltin && e.id !== EXTENSION_ID);
    assert.deepEqual(
      others.map((e) => e.id),
      [],
    );
    assert.equal(vscode.extensions.getExtension("ms-dotnettools.csdevkit"), undefined);
  });

  it("registers its commands", async () => {
    await api();
    const commands = await vscode.commands.getCommands(true);
    for (const id of [
      "sagaroRules.createRuleFromSelection",
      "sagaroRules.createRule",
      "sagaroRules.editRule",
      "sagaroRules.previewMatches",
      "sagaroRules.showSuggestions",
      "sagaroRules.showRules",
      "sagaroRules.restartServer",
      "sagaroRules.reloadProjects",
      "sagaroRules.openSettings",
    ]) {
      assert.ok(commands.includes(id), `${id} is missing`);
    }
  });

  it("starts the bundled server and lists the sample rules", async () => {
    const sagaro = await api();
    assert.equal(await sagaro.start(), true, "the server didn't start (see the Sagaro Rules output)");
    const result = (await sagaro.request("listRules", {})) as ListRulesResult;
    const ids = result.rules.map((r) => r.id).sort();
    assert.ok(ids.includes("SR0002"), `SR0002 (repo rule) missing from ${ids.join(", ")}`);
    assert.ok(ids.includes("SR0003"), `SR0003 (project rule) missing from ${ids.join(", ")}`);
    assert.deepEqual(result.errors, []);
    assert.equal(sagaro.status(), "ready");
  });

  it("previews DateTime.Now matches in Contoso.Orders", async () => {
    const sagaro = await api();
    const result = (await sagaro.request("previewMatches", {
      pattern: "System.DateTime.Now",
      maxResults: 50,
    })) as PreviewMatchesResult;
    assert.deepEqual(result.errors, []);
    assert.ok(result.totalMatches > 0, "expected DateTime.Now in the sample");
    assert.ok(result.matches.some((m) => m.path.endsWith("OrderService.cs")));
  });

  it("lists projects and reads a rule as the editor needs it", async () => {
    const sagaro = await api();
    const { projects } = (await sagaro.request("listProjects", {})) as ListProjectsResult;
    assert.deepEqual(
      projects.map((p) => p.name),
      ["Contoso.Orders"],
    );
    const rule = (await sagaro.request("readRule", {
      path: join(samples(), "Contoso.Orders", ".sagaro", "rules", "SR0003-no-new-httpclient.yaml"),
    })) as ReadRuleResult;
    assert.equal(rule.draft.id, "SR0003");
    assert.equal(rule.layer, "project");
    assert.ok(rule.projectPath?.endsWith("Contoso.Orders.csproj"));
  });

  it("speaks protocol 2 and creates a store rule outside the repo (SAGARO_HOME is a test folder)", async () => {
    const sagaro = await api();
    const home = process.env["SAGARO_HOME"];
    assert.ok(home, "run-integration.mjs sets SAGARO_HOME");
    assert.deepEqual(sagaro.capabilities(), {
      storeLayers: true,
      layers: ["global", "userRepo", "userProject", "repo", "project"],
    });
    const created = (await sagaro.bridgeRequest("createRule", {
      draft: { title: "Sagaro integration test store", severity: "info", match: "System.Console.Beep()" },
      layer: "userRepo",
      projectPath: null,
    })) as CreateRuleResult;
    assert.match(created.id, /^SR4\d{3}$/);
    assert.ok(created.path.toLowerCase().startsWith(home.toLowerCase()), `not in the store: ${created.path}`);
    const { rules } = (await sagaro.request("listRules", {})) as ListRulesResult;
    const listed = rules.find((r) => r.path.toLowerCase() === created.path.toLowerCase());
    assert.equal(listed?.layer, "userRepo");
  });

  it("reload gap, editor path: createRule through the bridge touches projectsToReload", async () => {
    const sagaro = await api();
    const csproj = join(samples(), "Contoso.Orders", "Contoso.Orders.csproj");
    const before = mtime(csproj);
    await new Promise((resolve) => setTimeout(resolve, 50));
    const created = (await sagaro.bridgeRequest("createRule", {
      draft: { title: "Sagaro integration test", severity: "info", match: "System.Console.WriteLine($x$)" },
      layer: "project",
      projectPath: csproj,
    })) as CreateRuleResult;
    assert.ok(created.path.includes(TEST_SLUG), `unexpected file name ${created.path}`);
    assert.ok(
      created.projectsToReload.some((p) => p.toLowerCase().endsWith("contoso.orders.csproj")),
      `projectsToReload: ${created.projectsToReload.join(", ")}`,
    );
    assert.ok(await waitUntil(() => mtime(csproj) > before, 5000), "the csproj wasn't touched");
  });

  it("reload gap, Ctrl+. path: a rule file written by someone else touches its project", async () => {
    const csproj = join(samples(), "Contoso.Orders", "Contoso.Orders.csproj");
    await new Promise((resolve) => setTimeout(resolve, 1500)); // let the previous touch settle
    const before = mtime(csproj);
    writeFileSync(
      join(samples(), "Contoso.Orders", ".sagaro", "rules", `SR4990-${TEST_SLUG}-file.yaml`),
      'id: SR4990\ntitle: "Sagaro integration test (file)"\nseverity: info\nmatch: "System.Console.ReadLine()"\n',
    );
    assert.ok(await waitUntil(() => mtime(csproj) > before, 8000), "the csproj wasn't touched");
  });
});
