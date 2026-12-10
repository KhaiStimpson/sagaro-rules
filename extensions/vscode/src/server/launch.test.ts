import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { launchServer } from "./launch";

const FIXTURE = fileURLToPath(new URL("../test/fixtures/fake-serve.cjs", import.meta.url));

function waitFor(check: () => boolean, timeoutMs = 5000): Promise<void> {
  const started = Date.now();
  return new Promise((resolve, reject) => {
    const tick = () => {
      if (check()) resolve();
      else if (Date.now() - started > timeoutMs) reject(new Error("timed out"));
      else setTimeout(tick, 10);
    };
    tick();
  });
}

describe("launchServer (real process, LSP framing over stdio)", () => {
  it("talks JSON-RPC, logs stderr, forwards notifications, cancels and shuts down", async () => {
    const lines: string[] = [];
    const notifications: { method: string; params: unknown }[] = [];
    const server = launchServer({
      command: process.execPath,
      args: [FIXTURE],
      cwd: process.cwd(),
      trace: "off",
      log: (line) => lines.push(line),
    });
    server.channel.onNotification((method, params) => notifications.push({ method, params }));

    const init = await server.channel.request("initialize", { workspace: "x.sln", clientName: "vscode" });
    expect(init).toMatchObject({ serverVersion: "fake", capabilities: { echo: { workspace: "x.sln" } } });

    await waitFor(() => notifications.some((n) => n.method === "sagaro/progress"));
    await waitFor(() => lines.includes("fake server: second line"));
    expect(lines).toContain("fake server: starting");

    const controller = new AbortController();
    const slow = server.channel.request("slow", { n: 1 }, controller.signal);
    setTimeout(() => controller.abort(), 50);
    await expect(slow).rejects.toMatchObject({ code: -32800 });
    await waitFor(() => notifications.some((n) => n.method === "test/cancelled"));

    await server.channel.request("shutdown", undefined);
    expect(await server.channel.request("shutdownParams", {})).toBe("none");
    server.channel.notify("exit");
    expect(await server.exited).toEqual({ code: 0, signal: null });
    server.channel.dispose();
  }, 15_000);

  it("reports a command that can't start as an exit", async () => {
    const lines: string[] = [];
    const server = launchServer({
      command: "definitely-not-a-real-command-sagaro",
      args: [],
      cwd: process.cwd(),
      trace: "off",
      log: (line) => lines.push(line),
    });
    expect(await server.exited).toEqual({ code: null, signal: null });
    expect(lines.join("\n")).toContain("Couldn't start definitely-not-a-real-command-sagaro");
    server.channel.dispose();
  });
});
