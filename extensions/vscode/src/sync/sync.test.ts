import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { DocumentSync } from "./documentSync";
import { FileChangeBatcher } from "./fileChanges";

beforeEach(() => {
  vi.useFakeTimers();
});
afterEach(() => {
  vi.useRealTimers();
});

describe("DocumentSync", () => {
  it("debounces didChange per file (~200 ms after the last keystroke)", () => {
    const notify = vi.fn();
    const sync = new DocumentSync(notify);
    sync.changed("/r/A.cs", "a");
    vi.advanceTimersByTime(150);
    sync.changed("/r/A.cs", "ab");
    sync.changed("/r/B.cs", "b");
    vi.advanceTimersByTime(150);
    expect(notify).not.toHaveBeenCalled();
    vi.advanceTimersByTime(50);
    expect(notify.mock.calls).toEqual([
      ["sagaro/didChange", { path: "/r/A.cs", text: "ab" }],
      ["sagaro/didChange", { path: "/r/B.cs", text: "b" }],
    ]);
  });

  it("sends text null on save or close, only for buffers the server holds", () => {
    const notify = vi.fn();
    const sync = new DocumentSync(notify);
    sync.released("/r/Never.cs");
    expect(notify).not.toHaveBeenCalled();

    sync.changed("/r/A.cs", "a");
    vi.advanceTimersByTime(200);
    sync.released("/r/A.cs");
    expect(notify).toHaveBeenLastCalledWith("sagaro/didChange", { path: "/r/A.cs", text: null });
    sync.released("/r/A.cs");
    expect(notify).toHaveBeenCalledTimes(2);
  });

  it("drops a pending change when the buffer is saved before it was sent", () => {
    const notify = vi.fn();
    const sync = new DocumentSync(notify);
    sync.changed("/r/A.cs", "a");
    sync.released("/r/A.cs");
    vi.advanceTimersByTime(500);
    expect(notify).not.toHaveBeenCalled();
  });

  it("flushes a pending change at once", () => {
    const notify = vi.fn();
    const sync = new DocumentSync(notify);
    sync.changed("/r/A.cs", "a");
    sync.flush("/r/A.cs");
    expect(notify).toHaveBeenCalledWith("sagaro/didChange", { path: "/r/A.cs", text: "a" });
    vi.advanceTimersByTime(500);
    expect(notify).toHaveBeenCalledTimes(1);
  });

  it("resends every dirty buffer after a server restart", () => {
    const notify = vi.fn();
    const sync = new DocumentSync(notify);
    sync.changed("/r/Old.cs", "old");
    sync.resync([{ path: "/r/A.cs", text: "a" }]);
    vi.advanceTimersByTime(500);
    expect(notify.mock.calls).toEqual([["sagaro/didChange", { path: "/r/A.cs", text: "a" }]]);
    sync.released("/r/A.cs");
    expect(notify).toHaveBeenLastCalledWith("sagaro/didChange", { path: "/r/A.cs", text: null });
  });
});

describe("FileChangeBatcher", () => {
  it("batches watcher events into one didChangeWatchedFiles", () => {
    const notify = vi.fn();
    const batcher = new FileChangeBatcher(notify);
    batcher.add("/r/A.cs", "changed");
    batcher.add("/r/.sagaro/rules/SR0004-x.yaml", "created");
    vi.advanceTimersByTime(100);
    expect(notify).toHaveBeenCalledWith("sagaro/didChangeWatchedFiles", {
      changes: [
        { path: "/r/A.cs", type: "changed" },
        { path: "/r/.sagaro/rules/SR0004-x.yaml", type: "created" },
      ],
    });
  });

  it("merges events for the same file and skips build output", () => {
    const notify = vi.fn();
    const batcher = new FileChangeBatcher(notify);
    batcher.add("/r/New.cs", "created");
    batcher.add("/r/New.cs", "changed");
    batcher.add("/r/Gone.cs", "created");
    batcher.add("/r/Gone.cs", "deleted");
    batcher.add("/r/Back.cs", "deleted");
    batcher.add("/r/Back.cs", "created");
    batcher.add("/r/App/obj/Debug/App.AssemblyInfo.cs", "changed");
    batcher.add("C:\\r\\App\\bin\\Debug\\x.cs", "changed");
    vi.advanceTimersByTime(100);
    expect(notify).toHaveBeenCalledWith("sagaro/didChangeWatchedFiles", {
      changes: [
        { path: "/r/New.cs", type: "created" },
        { path: "/r/Back.cs", type: "changed" },
      ],
    });
  });

  it("sends nothing when everything cancelled out", () => {
    const notify = vi.fn();
    const batcher = new FileChangeBatcher(notify);
    batcher.add("/r/Tmp.cs", "created");
    batcher.add("/r/Tmp.cs", "deleted");
    vi.advanceTimersByTime(100);
    expect(notify).not.toHaveBeenCalled();
  });
});
