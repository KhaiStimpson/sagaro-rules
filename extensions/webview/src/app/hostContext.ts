import { createContext } from "preact";
import { useContext } from "preact/hooks";
import type { HostClient } from "../bridge/client";
import type { ProjectInfo } from "../bridge/messages";

export type HostContextValue = {
  client: HostClient;
  projects: ProjectInfo[];
  workspaceRoot?: string;
};

export const HostContext = createContext<HostContextValue | undefined>(undefined);

export function useHost(): HostContextValue {
  const value = useContext(HostContext);
  if (!value) throw new Error("useHost must be used inside HostContext.Provider.");
  return value;
}
