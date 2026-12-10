// A stand-in for `sagaro-rules serve` over real stdio with LSP framing, for launch.test.ts.
const {
  createMessageConnection,
  ResponseError,
  StreamMessageReader,
  StreamMessageWriter,
} = require("vscode-jsonrpc/node");

const connection = createMessageConnection(
  new StreamMessageReader(process.stdin),
  new StreamMessageWriter(process.stdout),
);
let shutdownParams = "unset";

process.stderr.write("fake server: starting\nfake server: second line\n");

connection.onRequest("initialize", (params) => {
  setTimeout(() => {
    connection.sendNotification("sagaro/progress", { stage: "load", message: "Loading", done: 1, total: 2 });
  }, 5);
  return {
    protocolVersion: 1,
    serverVersion: "fake",
    msBuildVersion: "0",
    roslynVersion: "0",
    capabilities: { methods: [], echo: params },
  };
});

connection.onRequest("slow", (_params, token) => {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => resolve("finished"), 5000);
    token.onCancellationRequested(() => {
      clearTimeout(timer);
      connection.sendNotification("test/cancelled", {});
      // What StreamJsonRpc answers for a cancelled request.
      reject(new ResponseError(-32800, "Request cancelled."));
    });
  });
});

connection.onRequest("shutdown", (...args) => {
  // Without params the handler gets only the cancellation token; with params, (params, token).
  shutdownParams = args.length === 1 ? "none" : JSON.stringify(args[0]);
  return null;
});
connection.onRequest("shutdownParams", () => shutdownParams);
connection.onNotification("exit", () => process.exit(0));

connection.listen();
