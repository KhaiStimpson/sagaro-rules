import { useEffect, useId, useRef, useState } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { ServerSnapshot } from "../bridge/messages";
import { describeError } from "../ui/describeError";
import { plural } from "../ui/paths";
import { useDelayedLoading } from "../ui/useDelayedLoading";

export type StatusStripProps = {
  client: HostClient;
  server: ServerSnapshot;
};

function seconds(ms: number): string {
  return `${(ms / 1000).toLocaleString("en-AU", { maximumFractionDigits: 1 })} s`;
}

/**
 * "Show projects": the projects that didn't load, in a Gauge menu-styled popover (reveal motion from the kit),
 * reachable by keyboard and screen readers. Esc or a click outside closes it and returns focus to the button.
 */
function ProjectsPopover({ projects }: { projects: string[] }) {
  const id = useId();
  const [open, setOpen] = useState(false);
  const wrapper = useRef<HTMLSpanElement>(null);
  const button = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!open) return;
    const close = (refocus: boolean) => {
      setOpen(false);
      if (refocus) button.current?.focus();
    };
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        e.preventDefault();
        close(true);
      }
    };
    const onPointerDown = (e: PointerEvent) => {
      if (e.target instanceof Node && !wrapper.current?.contains(e.target)) close(false);
    };
    document.addEventListener("keydown", onKeyDown);
    document.addEventListener("pointerdown", onPointerDown);
    return () => {
      document.removeEventListener("keydown", onKeyDown);
      document.removeEventListener("pointerdown", onPointerDown);
    };
  }, [open]);

  return (
    <span class="status-popover" ref={wrapper}>
      <button
        ref={button}
        type="button"
        class="g-btn g-btn--ghost status-btn"
        aria-expanded={open}
        aria-controls={`${id}-projects`}
        onClick={() => setOpen((o) => !o)}
      >
        Show projects
      </button>
      <ul
        id={`${id}-projects`}
        class="g-menu status-menu"
        aria-label="Projects that didn't load fully"
        hidden={!open}
      >
        {projects.map((p) => (
          <li key={p} class="g-mono">
            {p}
          </li>
        ))}
      </ul>
    </span>
  );
}

/** The server's state in one line: starting, loading with progress, loaded, or failed with Retry. */
export function StatusStrip({ client, server }: StatusStripProps) {
  const id = useId();
  const [retryError, setRetryError] = useState<string | undefined>(undefined);
  const [retrying, setRetrying] = useState(false);
  const working = server.status === "starting" || server.status === "loading";
  const showProgress = useDelayedLoading(working);

  const retry = async () => {
    setRetrying(true);
    setRetryError(undefined);
    try {
      await client.request("restartServer", null);
    } catch (error) {
      setRetryError(describeError(error));
    } finally {
      setRetrying(false);
    }
  };

  const progress = server.progress;
  const determinate = progress?.total !== undefined && progress.total > 0 && progress.done !== undefined;
  const percent = determinate ? Math.round(((progress.done ?? 0) / (progress.total ?? 1)) * 100) : 0;
  const loaded = server.workspaceLoaded;
  const partial = loaded?.projectsNotLoaded ?? [];

  let label: string;
  if (server.status === "starting") label = "Starting the Sagaro Rules server…";
  else if (server.status === "loading")
    label = progress
      ? `${progress.message}${determinate ? ` (${progress.done} of ${progress.total})` : ""}`
      : "Loading the workspace…";
  else if (server.status === "ready" && loaded)
    label = `Workspace loaded: ${plural(loaded.projectCount, "project")}, ${plural(loaded.documentCount, "document")} in ${seconds(loaded.loadMs)}.`;
  else if (server.status === "ready") label = "Server ready.";
  else if (server.status === "stopped") label = server.message ?? "The server is stopped.";
  else label = server.message ?? "The server stopped unexpectedly.";

  return (
    <footer class="g-statusbar status-strip">
      <div class="status-line" role="status">
        {server.status === "failed" ? <span class="g-sev g-sev--crit">Error</span> : null}
        <span id={`${id}-label`}>{label}</span>
      </div>
      {working && showProgress ? (
        <div
          class={
            determinate
              ? "g-progress status-progress"
              : "g-progress g-progress--indeterminate status-progress"
          }
          role="progressbar"
          aria-labelledby={`${id}-label`}
          aria-valuemin={determinate ? 0 : undefined}
          aria-valuemax={determinate ? 100 : undefined}
          aria-valuenow={determinate ? percent : undefined}
          style={determinate ? { "--g-value": `${percent}%` } : undefined}
        >
          <span />
        </div>
      ) : null}
      {server.status === "ready" && partial.length > 0 ? (
        <div class="status-line">
          <span class="g-sev g-sev--warn">Warning</span>
          <span>
            {plural(partial.length, "project")} didn't load fully. Run{" "}
            <code class="g-mono">dotnet build</code>, then reload.
          </span>
          <ProjectsPopover projects={partial} />
          <button type="button" class="g-btn status-btn" onClick={retry} disabled={retrying}>
            Reload workspace
          </button>
        </div>
      ) : null}
      {server.status === "failed" || server.status === "stopped" ? (
        <div class="status-line">
          <button type="button" class="g-btn status-btn" onClick={retry} disabled={retrying}>
            {server.status === "failed" ? "Retry" : "Start server"}
          </button>
          {retryError ? <span>{retryError}</span> : null}
        </div>
      ) : null}
    </footer>
  );
}
