import { useEffect, useRef, useState } from "preact/hooks";
import tokens from "../styles/gauge/tokens.json";

/** A Gauge duration ("300ms") in ms. */
const ms = (value: string) => Number.parseFloat(value);

/**
 * Gauge `loading-delay` and `loading-min`, read from the vendored tokens.json (not the stylesheet, which jsdom
 * tests don't load). Not motion, so reduced motion keeps them.
 */
export const LOADING_DELAY_MS = ms(tokens.motion["loading-delay"]);
export const LOADING_MIN_MS = ms(tokens.motion["loading-min"]);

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
