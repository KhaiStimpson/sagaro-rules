import { useCallback, useEffect, useId, useRef, useState } from "preact/hooks";
import { useHost } from "../app/hostContext";
import type { RuleFileError, RuleLayer, RuleSummary } from "../protocol/types";
import { isRuleLayer, isStoreLayer, RULE_LAYERS } from "../protocol/types";
import { describeError } from "../ui/describeError";
import { ErrorCallout } from "../ui/ErrorCallout";
import { LoadingIndicator } from "../ui/LoadingIndicator";
import { LAYER_TEXT } from "../ui/layers";
import { plural, splitPath } from "../ui/paths";
import { isNotRunning, ruleStatus } from "../ui/ruleStatus";
import { SEVERITY_TEXT } from "../ui/severities";
import { useListKeys } from "../ui/useListKeys";

export type RulesPanelProps = {
  /** A rule id to scroll to and highlight (e.g. from a diagnostic). */
  focus?: string | undefined;
  onCreateRule: () => void;
  onEditRule: (rule: RuleSummary) => void;
};

type LoadState =
  | { status: "loading"; previous?: Loaded }
  | ({ status: "ready" } & Loaded)
  | { status: "error"; message: string };

type Loaded = { rules: RuleSummary[]; errors: RuleFileError[] };

/** Every rule the projects load (repo, project, rule packs and the user store), with its layer and whether it runs. */
export function RulesPanel({ focus, onCreateRule, onEditRule }: RulesPanelProps) {
  const { client, workspaceRoot } = useHost();
  const id = useId();
  const [load, setLoad] = useState<LoadState>({ status: "loading" });
  const [layer, setLayer] = useState<RuleLayer | "all">("all");
  const generation = useRef(0);
  const focused = useRef<HTMLLIElement>(null);
  const scrolled = useRef(false);
  const list = useRef<HTMLUListElement>(null);
  // J / K: each rule's file link.
  useListKeys(list, { item: ".rule-item", target: ".rule-file" });

  const refresh = useCallback(() => {
    const controller = new AbortController();
    const mine = ++generation.current;
    setLoad((l) => (l.status === "ready" ? { status: "loading", previous: l } : { status: "loading" }));
    client.request("listRules", {}, { signal: controller.signal }).then(
      (result) => {
        if (mine === generation.current)
          setLoad({ status: "ready", rules: result.rules, errors: result.errors ?? [] });
      },
      (error: unknown) => {
        if (mine === generation.current && !controller.signal.aborted)
          setLoad({ status: "error", message: describeError(error) });
      },
    );
    return () => controller.abort();
  }, [client]);

  useEffect(() => refresh(), [refresh]);
  // A rule file changed on disk (or createRule wrote one): list again.
  useEffect(() => client.onNotification("sagaro/rulesChanged", () => void refresh()), [client, refresh]);

  const loaded: Loaded | undefined =
    load.status === "ready" ? load : load.status === "loading" ? load.previous : undefined;
  const rules = loaded?.rules ?? [];
  const shown = layer === "all" ? rules : rules.filter((r) => r.layer === layer);
  const presentLayers = RULE_LAYERS.filter((l) => rules.some((r) => r.layer === l));
  const packCount = rules.filter((r) => r.layer === "pack").length;
  const storeCount = rules.filter((r) => isStoreLayer(r.layer)).length;

  // Scroll the focused rule into view once, when it first shows.
  useEffect(() => {
    if (scrolled.current || !focused.current) return;
    scrolled.current = true;
    focused.current.scrollIntoView?.({ block: "center" });
    focused.current.focus();
  });

  const open = (path: string) => client.notify("openLocation", { path });

  return (
    <section class="rules" aria-labelledby={`${id}-h`}>
      <div class="g-pane-h">
        <h1 id={`${id}-h`}>Rules</h1>
        {loaded ? (
          <span class="g-facts">
            {plural(rules.length, "rule")}
            {packCount > 0 ? `, ${packCount} from rule packs` : ""}
            {storeCount > 0 ? `, ${storeCount} from your store` : ""}
          </span>
        ) : null}
        <div class="g-actions">
          <label class="inline-label" for={`${id}-layer`}>
            Layer
          </label>
          <select
            id={`${id}-layer`}
            class="g-field"
            value={layer}
            disabled={!loaded || rules.length === 0}
            onChange={(e) => {
              const v = e.currentTarget.value;
              setLayer(isRuleLayer(v) ? v : "all");
            }}
          >
            <option value="all">All layers</option>
            {presentLayers.map((l) => (
              <option key={l} value={l}>
                {LAYER_TEXT[l].short}
              </option>
            ))}
          </select>
          <button
            type="button"
            class="g-btn g-btn--ghost"
            onClick={refresh}
            disabled={load.status === "loading"}
          >
            Refresh
          </button>
          <button type="button" class="g-btn g-btn--primary" onClick={onCreateRule}>
            New rule…
          </button>
        </div>
      </div>

      <div class="rules-body">
        <LoadingIndicator active={load.status === "loading" && !loaded} label="Listing rules…" />
        {load.status === "error" ? (
          <ErrorCallout title="Couldn't list the rules." retryLabel="Retry" onRetry={refresh}>
            <p>{load.message}</p>
          </ErrorCallout>
        ) : null}
        {loaded && rules.length === 0 ? (
          <div class="empty">
            <p class="empty-title">No rules yet.</p>
            <p>Create one with New rule, or from a suggestion.</p>
          </div>
        ) : null}
        {loaded && loaded.errors.length > 0 ? (
          <ErrorCallout
            title={`${plural(loaded.errors.length, "rule file")} with problems.`}
            level={loaded.errors.every((e) => e.severity === "warning") ? "warning" : "error"}
          >
            <ul class="rule-errors">
              {loaded.errors.map((e) => (
                <li key={`${e.path}:${e.line ?? 0}:${e.message}`}>
                  <button type="button" class="g-entity g-entity--sans" onClick={() => open(e.path)}>
                    {splitPath(e.path, workspaceRoot).name}
                    {e.line ? `:${e.line}` : ""}
                  </button>{" "}
                  {e.message}
                </li>
              ))}
            </ul>
          </ErrorCallout>
        ) : null}
        {shown.length > 0 ? (
          <ul ref={list} class="rule-list" aria-label="Rules">
            {shown.map((rule) => {
              const status = ruleStatus(rule);
              const by = status.by;
              const severity = SEVERITY_TEXT[rule.severity] ?? { label: rule.severity, className: "g-sev" };
              const isFocus = focus !== undefined && rule.id.toUpperCase() === focus.toUpperCase();
              const file = splitPath(rule.path, workspaceRoot);
              const titleId = `${id}-${rule.path}`;
              return (
                <li
                  key={rule.path}
                  ref={isFocus ? focused : undefined}
                  tabIndex={isFocus ? -1 : undefined}
                  class={isFocus ? "rule-item is-selected" : "rule-item"}
                  aria-labelledby={titleId}
                  aria-current={isFocus ? true : undefined}
                >
                  <div class="rule-h">
                    <h2 id={titleId} class="rule-title">
                      <span class="g-mono rule-id">{rule.id}</span> {rule.title}
                    </h2>
                    <span class={severity.className}>{severity.label}</span>
                    <span class="rule-layer">
                      {LAYER_TEXT[rule.layer]?.short ?? rule.layer}
                      {rule.pack ? `: ${rule.pack}` : ""}
                    </span>
                  </div>
                  <p class="rule-status">
                    {isNotRunning(status) ? (
                      <>
                        <span class="g-sev g-sev--warn">Not running</span>{" "}
                      </>
                    ) : null}
                    {status.text}
                    {by ? (
                      <>
                        {" "}
                        <button type="button" class="g-entity g-entity--sans" onClick={() => open(by)}>
                          {splitPath(by, workspaceRoot).name}
                        </button>
                        {status.after}
                      </>
                    ) : null}
                    {status.kind === "runs" || status.kind === "partly" ? (
                      <span class="rule-projects"> in {rule.projects?.join(", ")}</span>
                    ) : null}
                  </p>
                  <div class="row">
                    <button
                      type="button"
                      class="g-entity g-entity--sans rule-file"
                      aria-describedby={titleId}
                      onClick={() => open(rule.path)}
                    >
                      {file.name}
                    </button>
                    {file.folder ? <span class="hint rule-folder">{file.folder}</span> : null}
                    {rule.turnsOn ? null : (
                      <button
                        type="button"
                        class="g-btn g-btn--ghost rule-edit"
                        aria-describedby={titleId}
                        onClick={() => onEditRule(rule)}
                      >
                        {rule.layer === "pack" ? "Override" : "Edit"}
                      </button>
                    )}
                  </div>
                </li>
              );
            })}
          </ul>
        ) : null}
      </div>
    </section>
  );
}
