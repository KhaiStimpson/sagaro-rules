import type { PreviewMatch } from "../protocol/types";
import { plural, splitPath } from "../ui/paths";
import { MatchRow } from "./MatchRow";

export type MatchListProps = {
  matches: PreviewMatch[];
  workspaceRoot?: string;
  onOpen: (match: PreviewMatch) => void;
};

type FileGroup = { path: string; project: string; matches: PreviewMatch[] };

export function groupByFile(matches: PreviewMatch[]): FileGroup[] {
  const groups = new Map<string, FileGroup>();
  for (const m of matches) {
    let g = groups.get(m.path);
    if (!g) {
      g = { path: m.path, project: m.project, matches: [] };
      groups.set(m.path, g);
    }
    g.matches.push(m);
  }
  for (const g of groups.values()) {
    g.matches.sort(
      (a, b) => a.range.start.line - b.range.start.line || a.range.start.character - b.range.start.character,
    );
  }
  return [...groups.values()];
}

/** Matches grouped by file, then by line. Each line opens the code in the editor. */
export function MatchList({ matches, workspaceRoot, onOpen }: MatchListProps) {
  return (
    <ul class="match-files" aria-label="Matches by file">
      {groupByFile(matches).map((group) => {
        const { name, folder } = splitPath(group.path, workspaceRoot);
        return (
          <li key={group.path} class="match-file">
            <div class="match-file-h">
              <span class="file-name">{name}</span>
              {folder ? <span class="file-folder">{folder}</span> : null}
              <span class="file-count">{plural(group.matches.length, "match", "matches")}</span>
            </div>
            <ul class="match-rows">
              {group.matches.map((m) => (
                <MatchRow
                  key={`${m.range.start.line}:${m.range.start.character}`}
                  match={m}
                  fileName={name}
                  onOpen={onOpen}
                />
              ))}
            </ul>
          </li>
        );
      })}
    </ul>
  );
}
