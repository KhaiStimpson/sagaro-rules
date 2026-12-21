import type { Severity } from "../protocol/types";

/** How the UI names severities, and the Gauge badge each gets in the rules list. */
export const SEVERITY_TEXT: Record<Severity, { label: string; className: string }> = {
  error: { label: "Error", className: "g-sev g-sev--crit" },
  warning: { label: "Warning", className: "g-sev g-sev--warn" },
  info: { label: "Info", className: "g-sev" },
  hidden: { label: "Hidden", className: "g-sev" },
};
