import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { TouchFs } from "./projectTouch";
import { ProjectTouchQueue } from "./projectTouch";

const NOW = new Date("2026-12-10T09:00:00Z");

function fakeFs(failing: string[] = []) {
  const calls: { path: string; atime: Date; mtime: Date }[] = [];
  let active = 0;
  let maxActive = 0;
  const fs: TouchFs = {
    async utimes(path, atime, mtime) {
      active++;
      maxActive = Math.max(maxActive, active);
      await Promise.resolve();
      active--;
      if (failing.includes(path)) throw new Error("EPERM: operation not permitted");
      calls.push({ path, atime, mtime });
    },
  };
  return { fs, calls, maxActive: () => maxActive };
}

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

describe("ProjectTouchQueue", () => {
  it("waits, then touches each project once with the same timestamp", async () => {
    const { fs, calls } = fakeFs();
    const queue = new ProjectTouchQueue(fs, { platform: "win32", now: () => NOW });
    const done = queue.touch(["C:\\r\\A\\A.csproj", "C:\\r\\B\\B.csproj"]);
    await vi.advanceTimersByTimeAsync(200);
    expect(calls).toHaveLength(0);
    await vi.advanceTimersByTimeAsync(100);
    expect(await done).toEqual({ touched: ["C:\\r\\A\\A.csproj", "C:\\r\\B\\B.csproj"], failed: [] });
    expect(calls.map((c) => c.path)).toEqual(["C:\\r\\A\\A.csproj", "C:\\r\\B\\B.csproj"]);
    expect(calls.every((c) => c.atime === NOW && c.mtime === NOW)).toBe(true);
  });

  it("merges requests that arrive together, and de-duplicates paths case-insensitively on Windows", async () => {
    const { fs, calls } = fakeFs();
    const queue = new ProjectTouchQueue(fs, { platform: "win32", now: () => NOW });
    const first = queue.touch(["C:\\r\\A\\A.csproj"]);
    await vi.advanceTimersByTimeAsync(100);
    const second = queue.touch(["c:\\r\\a\\a.csproj", "C:\\r\\B\\B.csproj"]);
    await vi.advanceTimersByTimeAsync(250);
    expect(calls.map((c) => c.path)).toEqual(["C:\\r\\A\\A.csproj", "C:\\r\\B\\B.csproj"]);
    expect((await first).touched).toEqual(["C:\\r\\A\\A.csproj"]);
    expect((await second).touched).toEqual(["C:\\r\\A\\A.csproj", "C:\\r\\B\\B.csproj"]);
  });

  it("touches in batches of batchSize", async () => {
    const { fs, calls, maxActive } = fakeFs();
    const queue = new ProjectTouchQueue(fs, { platform: "linux", batchSize: 3 });
    const paths = Array.from({ length: 10 }, (_, i) => `/r/P${i}/P${i}.csproj`);
    const done = queue.touch(paths);
    await vi.advanceTimersByTimeAsync(300);
    await done;
    expect(calls).toHaveLength(10);
    expect(maxActive()).toBe(3);
  });

  it("reports files it couldn't touch and keeps going", async () => {
    const { fs, calls } = fakeFs(["/r/B/B.csproj"]);
    const log = vi.fn();
    const queue = new ProjectTouchQueue(fs, { platform: "linux", log });
    const done = queue.touch(["/r/A/A.csproj", "/r/B/B.csproj"]);
    await vi.advanceTimersByTimeAsync(300);
    expect(await done).toEqual({
      touched: ["/r/A/A.csproj"],
      failed: [{ path: "/r/B/B.csproj", message: "EPERM: operation not permitted" }],
    });
    expect(calls).toHaveLength(1);
    expect(log).toHaveBeenCalledWith("Couldn't touch /r/B/B.csproj: EPERM: operation not permitted");
  });

  it("resolves at once for an empty list", async () => {
    const { fs } = fakeFs();
    const queue = new ProjectTouchQueue(fs, { platform: "linux" });
    expect(await queue.touch([])).toEqual({ touched: [], failed: [] });
  });
});
