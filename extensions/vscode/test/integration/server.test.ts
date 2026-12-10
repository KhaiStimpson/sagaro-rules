import * as assert from "node:assert/strict";
import * as vscode from "vscode";
import type { SagaroRulesApi } from "../../src/extension";
import type { ListRulesResult, PreviewMatchesResult } from "../../src/protocol";

const EXTENSION_ID = "sagaro.sagaro-rules";

async function api(): Promise<SagaroRulesApi> {
  const extension = vscode.extensions.getExtension<SagaroRulesApi>(EXTENSION_ID);
  assert.ok(extension, `${EXTENSION_ID} isn't loaded`);
  return extension.activate();
}

describe("Sagaro Rules in VS Code (samples/)", () => {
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
      "sagaroRules.restartServer",
      "sagaroRules.reloadProjects",
    ]) {
      assert.ok(commands.includes(id), `${id} is missing`);
    }
  });

  it("starts the server and lists the sample rules", async () => {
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
    assert.ok(result.matches.every((m) => m.path.endsWith(".cs")));
  });
});
