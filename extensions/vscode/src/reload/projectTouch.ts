import { errorMessage } from "../errorMessage";
import type { Platform } from "../paths";
import { pathKey } from "../paths";

export type TouchFs = {
  /** `fs.promises.utimes`: sets the timestamps, leaves the content alone. */
  utimes(path: string, atime: Date, mtime: Date): Promise<void>;
};

export type TouchReport = {
  touched: string[];
  failed: { path: string; message: string }[];
};

export type TouchQueueOptions = {
  platform: Platform;
  /** How long to gather requests before touching (several rules created at once → one reload). */
  delayMs?: number;
  /** Files touched at a time. */
  batchSize?: number;
  now?: () => Date;
  log?: (message: string) => void;
};

type Waiter = { keys: Set<string>; resolve: (report: TouchReport) => void };

/**
 * Touches `.csproj` files (timestamp only) so the C# extension re-evaluates them and picks up a
 * new rule file: the fix the spike measured for "new rule file not picked up until project reload".
 * Requests that arrive close together are merged, and each file is touched once per flush.
 */
export class ProjectTouchQueue {
  private readonly queued = new Map<string, string>();
  private waiters: Waiter[] = [];
  private timer: ReturnType<typeof setTimeout> | undefined;
  private readonly delayMs: number;
  private readonly batchSize: number;
  private readonly now: () => Date;

  constructor(
    private readonly fs: TouchFs,
    private readonly options: TouchQueueOptions,
  ) {
    this.delayMs = options.delayMs ?? 250;
    this.batchSize = Math.max(1, options.batchSize ?? 8);
    this.now = options.now ?? (() => new Date());
  }

  /** Queues `paths`; resolves with what happened to them once the batch ran. */
  touch(paths: readonly string[]): Promise<TouchReport> {
    const keys = new Set<string>();
    for (const path of paths) {
      const key = pathKey(path, this.options.platform);
      keys.add(key);
      if (!this.queued.has(key)) this.queued.set(key, path);
    }
    if (keys.size === 0) return Promise.resolve({ touched: [], failed: [] });
    const promise = new Promise<TouchReport>((resolve) => this.waiters.push({ keys, resolve }));
    if (this.timer === undefined) this.timer = setTimeout(() => void this.flush(), this.delayMs);
    return promise;
  }

  dispose(): void {
    if (this.timer !== undefined) clearTimeout(this.timer);
    this.timer = undefined;
  }

  private async flush(): Promise<void> {
    this.timer = undefined;
    const batch = [...this.queued];
    const waiters = this.waiters;
    this.queued.clear();
    this.waiters = [];

    const touched = new Map<string, string>();
    const failed = new Map<string, { path: string; message: string }>();
    const time = this.now();
    for (let i = 0; i < batch.length; i += this.batchSize) {
      await Promise.all(
        batch.slice(i, i + this.batchSize).map(async ([key, path]) => {
          try {
            await this.fs.utimes(path, time, time);
            touched.set(key, path);
          } catch (error) {
            const message = errorMessage(error);
            failed.set(key, { path, message });
            this.options.log?.(`Couldn't touch ${path}: ${message}`);
          }
        }),
      );
    }
    if (touched.size > 0) this.options.log?.(`Touched ${touched.size} project file(s) so they reload.`);

    for (const waiter of waiters) {
      const report: TouchReport = { touched: [], failed: [] };
      for (const key of waiter.keys) {
        const ok = touched.get(key);
        if (ok) report.touched.push(ok);
        const bad = failed.get(key);
        if (bad) report.failed.push(bad);
      }
      waiter.resolve(report);
    }
  }
}
