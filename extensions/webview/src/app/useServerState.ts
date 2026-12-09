import { useEffect, useState } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { ServerSnapshot } from "../bridge/messages";

/** Tracks the server through host status, progress and workspace-loaded notifications. */
export function useServerState(client: HostClient, initial: ServerSnapshot | undefined): ServerSnapshot {
  const [state, setState] = useState<ServerSnapshot>(initial ?? { status: "starting" });

  useEffect(() => {
    const offs = [
      client.onNotification("host/serverStatus", ({ status, message }) =>
        setState((s) => {
          const next: ServerSnapshot = { ...s, status };
          if (message) next.message = message;
          else delete next.message;
          if (status === "starting") {
            delete next.progress;
            delete next.workspaceLoaded;
          }
          return next;
        }),
      ),
      client.onNotification("sagaro/progress", (progress) =>
        setState((s) => ({ ...s, status: s.status === "ready" ? "ready" : "loading", progress })),
      ),
      client.onNotification("sagaro/workspaceLoaded", (loaded) =>
        setState((s) => {
          const next: ServerSnapshot = {
            ...s,
            workspaceLoaded: loaded,
            status: loaded.error ? "failed" : "ready",
          };
          if (loaded.error) next.message = loaded.error;
          else delete next.message;
          return next;
        }),
      ),
    ];
    return () => {
      for (const off of offs) off();
    };
  }, [client]);

  return state;
}
