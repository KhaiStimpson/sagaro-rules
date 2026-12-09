/** Splits a path into its file name and the folder it is in, relative to `root` when inside it. */
export function splitPath(path: string, root?: string): { name: string; folder: string } {
  const normal = path.replace(/\\/g, "/");
  let rel = normal;
  if (root) {
    const r = root.replace(/\\/g, "/").replace(/\/+$/, "");
    if (normal.toLowerCase().startsWith(`${r.toLowerCase()}/`)) rel = normal.slice(r.length + 1);
  }
  const slash = rel.lastIndexOf("/");
  return slash < 0 ? { name: rel, folder: "" } : { name: rel.slice(slash + 1), folder: rel.slice(0, slash) };
}

export function plural(count: number, one: string, many: string = `${one}s`): string {
  return `${count.toLocaleString("en-AU")} ${count === 1 ? one : many}`;
}
