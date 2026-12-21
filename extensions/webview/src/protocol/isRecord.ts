/** Narrows untrusted data (a message, a saved state, parsed YAML) to an object with named fields. */
export function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
