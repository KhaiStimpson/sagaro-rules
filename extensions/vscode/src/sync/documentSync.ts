import type * as vscode from "vscode";
import type { DidChangeParams } from "../protocol";

export const DID_CHANGE_DELAY_MS = 200;

/** A C# file on disk: the documents the server hears about. */
export function isCSharp(document: vscode.TextDocument): boolean {
  return (
    document.uri.scheme === "file" && (document.languageId === "csharp" || document.fileName.endsWith(".cs"))
  );
}

type Notify = (method: "sagaro/didChange", params: DidChangeParams) => void;

/**
 * Forwards unsaved C# buffers to the server as `sagaro/didChange`, debounced per file, and
 * `text: null` once a buffer is saved or closed (the file on disk is the truth again).
 */
export class DocumentSync {
  private readonly pending = new Map<string, { text: string; timer: ReturnType<typeof setTimeout> }>();
  /** Files whose buffer text the server currently holds. */
  private readonly buffered = new Set<string>();

  constructor(
    private readonly notify: Notify,
    private readonly delayMs = DID_CHANGE_DELAY_MS,
  ) {}

  /** A dirty buffer changed. */
  changed(path: string, text: string): void {
    const existing = this.pending.get(path);
    if (existing) clearTimeout(existing.timer);
    const timer = setTimeout(() => this.send(path), this.delayMs);
    this.pending.set(path, { text, timer });
  }

  /** Saved, reverted or closed: the server should read the file from disk again. */
  released(path: string): void {
    const existing = this.pending.get(path);
    if (existing) {
      clearTimeout(existing.timer);
      this.pending.delete(path);
    }
    if (this.buffered.delete(path)) this.notify("sagaro/didChange", { path, text: null });
  }

  /** Sends a pending change now (before a request that must see it). */
  flush(path?: string): void {
    const paths = path === undefined ? [...this.pending.keys()] : [path];
    for (const p of paths) {
      const existing = this.pending.get(p);
      if (!existing) continue;
      clearTimeout(existing.timer);
      this.send(p);
    }
  }

  /** The server restarted and knows nothing: send every dirty buffer again, at once. */
  resync(dirty: readonly { path: string; text: string }[]): void {
    this.cancelAll();
    this.buffered.clear();
    for (const { path, text } of dirty) {
      this.buffered.add(path);
      this.notify("sagaro/didChange", { path, text });
    }
  }

  dispose(): void {
    this.cancelAll();
  }

  private cancelAll(): void {
    for (const { timer } of this.pending.values()) clearTimeout(timer);
    this.pending.clear();
  }

  private send(path: string): void {
    const existing = this.pending.get(path);
    if (!existing) return;
    this.pending.delete(path);
    this.buffered.add(path);
    this.notify("sagaro/didChange", { path, text: existing.text });
  }
}
