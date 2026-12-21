import * as path from "node:path";

export type Platform = NodeJS.Platform;

/** `path.win32` or `path.posix`, so the logic can be tested for either platform anywhere. */
export function pathApi(platform: Platform): path.PlatformPath {
  return platform === "win32" ? path.win32 : path.posix;
}

/** A comparable key for a path: normalized, and case-folded where the file system usually is. */
export function pathKey(p: string, platform: Platform): string {
  const api = pathApi(platform);
  let normalized = api.normalize(p);
  if (normalized.length > 1 && (normalized.endsWith("/") || normalized.endsWith("\\"))) {
    normalized = normalized.slice(0, -1);
  }
  return platform === "win32" || platform === "darwin" ? normalized.toLowerCase() : normalized;
}

export function samePath(a: string, b: string, platform: Platform): boolean {
  return pathKey(a, platform) === pathKey(b, platform);
}

/** True when `child` is `parent` or inside it. */
export function isUnder(child: string, parent: string, platform: Platform): boolean {
  const api = pathApi(platform);
  const c = pathKey(child, platform);
  const p = pathKey(parent, platform);
  return c === p || c.startsWith(p.endsWith(api.sep) ? p : p + api.sep);
}

/** True for paths inside build output or tool folders, whose changes the server never needs. */
export function isIgnoredPath(p: string): boolean {
  return /[\\/](bin|obj|node_modules|\.git|\.vs)[\\/]/i.test(p);
}

/** The same folders as `isIgnoredPath`, for `vscode.workspace.findFiles`. */
export const EXCLUDE_GLOB = "**/{bin,obj,node_modules,.git,.vs}/**";
