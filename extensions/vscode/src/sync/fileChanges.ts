import { isIgnoredPath } from "../paths";
import type { DidChangeWatchedFilesParams, FileChangeType } from "../protocol";

export const WATCHED_FILES_DELAY_MS = 100;

/** Files the server cares about: sources, project and solution files, and everything under .sagaro. */
export const WATCH_GLOB = "**/{*.cs,*.csproj,*.props,*.targets,*.sln,*.slnx,*.slnf,global.json,.sagaro/**}";

type Notify = (method: "sagaro/didChangeWatchedFiles", params: DidChangeWatchedFilesParams) => void;

function merge(previous: FileChangeType | undefined, next: FileChangeType): FileChangeType | undefined {
  if (previous === undefined) return next;
  if (previous === "created" && next === "changed") return "created";
  if (previous === "created" && next === "deleted") return undefined; // never existed, as far as the server knows
  if (previous === "deleted" && next === "created") return "changed";
  return next;
}

/** Batches VS Code file watcher events into `sagaro/didChangeWatchedFiles` (server: watchFiles:false). */
export class FileChangeBatcher {
  private readonly changes = new Map<string, FileChangeType>();
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor(
    private readonly notify: Notify,
    private readonly delayMs = WATCHED_FILES_DELAY_MS,
  ) {}

  add(path: string, type: FileChangeType): void {
    if (isIgnoredPath(path)) return;
    const merged = merge(this.changes.get(path), type);
    if (merged === undefined) this.changes.delete(path);
    else this.changes.set(path, merged);
    if (this.timer === undefined) this.timer = setTimeout(() => this.flush(), this.delayMs);
  }

  flush(): void {
    if (this.timer !== undefined) clearTimeout(this.timer);
    this.timer = undefined;
    if (this.changes.size === 0) return;
    const changes = [...this.changes].map(([path, type]) => ({ path, type }));
    this.changes.clear();
    this.notify("sagaro/didChangeWatchedFiles", { changes });
  }

  dispose(): void {
    if (this.timer !== undefined) clearTimeout(this.timer);
    this.timer = undefined;
    this.changes.clear();
  }
}
