import { useId } from "preact/hooks";
import { useDelayedLoading } from "./useDelayedLoading";

export type LoadingIndicatorProps = {
  active: boolean;
  /** Written label; indeterminate progress always has one. */
  label: string;
};

/** Gauge indeterminate progress, shown after `loading-delay` and kept for `loading-min`. */
export function LoadingIndicator({ active, label }: LoadingIndicatorProps) {
  const visible = useDelayedLoading(active);
  const id = useId();
  if (!visible) return null;
  return (
    <div class="loading g-appear" role="status">
      <span id={id} class="loading-label">
        {label}
      </span>
      <div class="g-progress g-progress--indeterminate" role="progressbar" aria-labelledby={id}>
        <span />
      </div>
    </div>
  );
}
