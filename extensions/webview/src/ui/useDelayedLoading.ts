import { useEffect, useRef, useState } from "preact/hooks";

/** Gauge `loading-delay` and `loading-min` (tokens.json). Not motion, so reduced motion keeps them. */
export const LOADING_DELAY_MS = 300;
export const LOADING_MIN_MS = 400;

/**
 * Whether a loading indicator should be visible: only once work has run for `loading-delay`,
 * and then for at least `loading-min`, so fast work never flickers.
 */
export function useDelayedLoading(active: boolean): boolean {
  const [visible, setVisible] = useState(false);
  const shownAt = useRef<number | undefined>(undefined);

  useEffect(() => {
    if (active) {
      if (visible) return;
      const timer = setTimeout(() => {
        shownAt.current = Date.now();
        setVisible(true);
      }, LOADING_DELAY_MS);
      return () => clearTimeout(timer);
    }
    if (!visible) return;
    const elapsed = Date.now() - (shownAt.current ?? 0);
    const remaining = Math.max(0, LOADING_MIN_MS - elapsed);
    const timer = setTimeout(() => {
      shownAt.current = undefined;
      setVisible(false);
    }, remaining);
    return () => clearTimeout(timer);
  }, [active, visible]);

  return visible;
}
