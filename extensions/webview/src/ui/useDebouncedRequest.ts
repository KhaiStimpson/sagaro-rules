import { useEffect, useRef, useState } from "preact/hooks";
import { isAbortError } from "../bridge/client";
import { describeError } from "./describeError";

export type RequestState<R> =
  | { status: "idle" }
  | { status: "loading"; previous?: R }
  | { status: "ready"; result: R }
  | { status: "error"; message: string; previous?: R };

export const DEBOUNCE_MS = 250;

/**
 * Runs `run(input)` `delay` ms after `input` last changed (compared by JSON), aborting the
 * request before it. `undefined` input means "nothing to ask" and resets to idle.
 */
export function useDebouncedRequest<I, R>(
  input: I | undefined,
  run: (input: I, signal: AbortSignal) => Promise<R>,
  delay: number = DEBOUNCE_MS,
): RequestState<R> {
  const [state, setState] = useState<RequestState<R>>({ status: "idle" });
  const runRef = useRef(run);
  runRef.current = run;
  const lastResult = useRef<R | undefined>(undefined);
  const key = input === undefined ? undefined : JSON.stringify(input);

  // `key` stands for `input`: the effect reruns only when the input's JSON changes.
  useEffect(() => {
    if (input === undefined) {
      lastResult.current = undefined;
      setState({ status: "idle" });
      return;
    }
    const controller = new AbortController();
    const timer = setTimeout(() => {
      setState({ status: "loading", previous: lastResult.current });
      runRef.current(input, controller.signal).then(
        (result) => {
          if (controller.signal.aborted) return;
          lastResult.current = result;
          setState({ status: "ready", result });
        },
        (error: unknown) => {
          if (controller.signal.aborted || isAbortError(error)) return;
          setState({ status: "error", message: describeError(error), previous: lastResult.current });
        },
      );
    }, delay);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [key, delay]);

  return state;
}
