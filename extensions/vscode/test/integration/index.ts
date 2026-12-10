import { join } from "node:path";
import Mocha from "mocha";

/** Entry point @vscode/test-electron calls inside the extension host. */
export function run(): Promise<void> {
  const mocha = new Mocha({ ui: "bdd", color: true, timeout: 180_000 });
  mocha.addFile(join(__dirname, "server.test.js"));
  return new Promise((resolve, reject) => {
    mocha.run((failures) =>
      failures > 0 ? reject(new Error(`${failures} integration test(s) failed.`)) : resolve(),
    );
  });
}
