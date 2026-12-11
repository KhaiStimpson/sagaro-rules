import type { RefObject } from "preact";
import { useEffect } from "preact/hooks";

export type ListKeysOptions = {
  /** Selects the list's records (direct items) inside the list element. */
  item: string;
  /** Selects, inside a record, what J/K focuses: the first match wins. */
  target: string;
  /** While an element matching this is inside the list (e.g. an open form), J/K do nothing. */
  pausedBy?: string;
};

/**
 * J / K: next / previous record in a list (Sagaro app standard §10; the one key pair IDE-hosted UIs add).
 * Focus only, no selection (there is no inspector). From outside the list J goes to the first record and K to
 * the last; there is no wrap at the ends. Ignored while a text field or select has focus, with Ctrl / Alt / Meta
 * held, and while `pausedBy` is open.
 */
export function useListKeys(list: RefObject<HTMLElement>, { item, target, pausedBy }: ListKeysOptions) {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "j" && event.key !== "k") return;
      if (event.ctrlKey || event.altKey || event.metaKey || event.defaultPrevented) return;
      const el = list.current;
      if (!el) return;
      const from = event.target instanceof Element ? event.target : null;
      if (from?.closest("input, textarea, select, [contenteditable]:not([contenteditable='false'])")) return;
      if (pausedBy && el.querySelector(pausedBy)) return;

      const items = Array.from(el.querySelectorAll<HTMLElement>(item)).filter((i) => i.parentElement === el);
      if (items.length === 0) return;
      const active = document.activeElement;
      const current = active ? items.findIndex((i) => i.contains(active)) : -1;
      const next =
        current < 0 ? (event.key === "j" ? 0 : items.length - 1) : current + (event.key === "j" ? 1 : -1);
      const record = items[next];
      if (!record) return; // past the end: no wrap
      const focusable = record.querySelector<HTMLElement>(target);
      if (!focusable) return;
      event.preventDefault();
      focusable.focus();
      record.scrollIntoView?.({ block: "nearest" });
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [list, item, target, pausedBy]);
}
