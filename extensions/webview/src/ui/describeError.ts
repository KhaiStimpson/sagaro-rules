/** A plain sentence for an error from the host or server. */
export function describeError(error: unknown): string {
  if (error instanceof Error && error.message) return error.message;
  if (typeof error === "string" && error) return error;
  return "Something went wrong talking to the Sagaro Rules server.";
}
