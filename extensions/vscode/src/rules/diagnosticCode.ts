import type * as vscode from "vscode";

/** A diagnostic's code as text, e.g. `SR0001` or `CS0168`. */
export function diagnosticCode(code: vscode.Diagnostic["code"]): string | undefined {
  if (typeof code === "string" || typeof code === "number") return String(code);
  return code ? String(code.value) : undefined;
}
