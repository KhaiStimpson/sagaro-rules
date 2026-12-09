import "./styles/gauge/theme.css";
import "./styles/gauge/components.css";
import "./styles/app.css";
import { render } from "preact";
import { start } from "./app/start";
import { detectTransport } from "./bridge/transports";
import { ErrorCallout } from "./ui/ErrorCallout";

/** Entry point of dist/webview.js: find the host, then boot. */
const root = document.getElementById("app") ?? document.body;
const transport = detectTransport();
if (transport) {
  void start(transport, root);
} else {
  document.body.classList.add("g-root");
  render(
    <ErrorCallout title="No host found.">
      <p>This page runs inside the Sagaro Rules extension for VS Code or Visual Studio.</p>
    </ErrorCallout>,
    root,
  );
}
