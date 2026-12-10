# Sagaro Rules PR bot

**A reviewer types `/rule warn "Use IClock instead"` on a line, and the bot opens a PR that adds the rule.** It never commits a rule directly: rules are code, so they get reviewed like code (design section 8.4).

The bot is a GitHub App (`src/Sagaro.Rules.PrBot`, ASP.NET Core minimal API). It is built and tested, but **not registered anywhere yet**: see [Setting up a real GitHub App](#setting-up-a-real-github-app-not-done).

## What it does

| You do | The bot does |
|---|---|
| Comment `/rule warn "message"` (or `error`, `info`) on a line of a PR | Finds the call, member access or `new` on that line, bans it in a new rule, opens a PR with the rule file, and replies with the link |
| Comment a ` ```suggestion ` block **and** `/rule replace` (or `/rule warn "message"`) | Turns the before/after into a replace rule with a code fix, with the suggestion as the rule's `examples`, opens a PR, and replies |
| Merge a PR whose reviewers left plain suggestion blocks | Remembers them. When the same fix has been suggested 3 times by 2 reviewers, opens a PR: *"This fix was suggested 3 times by 2 reviewers"*, with links to each suggestion |

Every rule PR goes from a branch `sagaro-rules/SRxxxx-<slug>` (cut from the tip of the PR's base branch) into that base branch, adds one file to `.sagaro/rules/`, and is titled `feat(rules): add SRxxxx <title>`. The body says what the rule flags first, then the evidence. The reviewer is credited as `` `login` `` in backticks, so nobody gets an @-mention.

## Commands

| Comment | Result |
|---|---|
| `/rule warn "Use IClock instead of DateTime.Now"` | Ban rule, severity `warning` (`warn` and `warning` both work) |
| `/rule error "..."`, `/rule info "..."` | Same, with that severity |
| ` ```suggestion ` block + `/rule replace` | Replace rule, severity `warning`, message from the inferred title |
| ` ```suggestion ` block + `/rule replace "message"` | Replace rule with your message |
| ` ```suggestion ` block + `/rule error "message"` | Replace rule with that severity and message |
| Anything else after `/rule` | A reply: *"I understand `/rule warn "message"`, `/rule error "message"`, `/rule info "message"` and `/rule replace` with a suggestion block."* |

The `/rule` line can be anywhere in the comment, but not inside a code block. Curly quotes work.

Reactions say where it got to: 👀 when it starts, 🚀 when the PR is open, 👍 when an existing rule already covers it, 😕 when it couldn't help (the reply says why).

### What it ignores

- Comments from bots, including itself (any `[bot]` login or `Bot` account type).
- Edited and deleted comments: only new ones are read.
- Comments on files that aren't `.cs`.
- Comments without `/rule`. A plain suggestion block never gets a reply; it is mined when the PR merges.

### Which code a `/rule` comment bans

The bot compiles the commented file on its own (framework references and the SDK's implicit usings), then looks at every call, member access and `new` on the commented lines (`start_line` to `line` for a multi-line comment). It picks, in order:

1. the one your message names (*"instead of DateTime.Now"* picks `DateTime.Now`);
2. static members and constructors, most specific first (in `DateTime.Now.AddDays(30)` that's `DateTime.Now`);
3. instance calls, outermost first;
4. the first on the line.

The reply says which it picked and what else was on the line. Types declared elsewhere in the repo don't bind when one file is compiled alone; then the pattern is built from the syntax (arguments become `$arg1$`, a variable receiver becomes `$target$`) and the reply and PR say *"matches by name only: check it before merging"*.

### Ids and duplicates

Before opening a PR the bot reads `.sagaro/rules/` at the tip of the base branch:

- If a rule there already has the same `match` (ignoring placeholder names, types and whitespace), and for a replace rule the same `replace`, it replies with that rule instead of opening a PR.
- The new id is the lowest free one (`RuleFileWriter.NextFreeId`), also skipping ids on open `sagaro-rules/SRxxxx-*` branches, so two rule PRs in flight don't collide.
- The rule file must load and compile (`CompiledRuleSet`) before anything is pushed; if it doesn't, the reply says why and no branch is created.

## Endpoints

| | |
|---|---|
| `POST /api/github/webhooks` | Checks `X-Hub-Signature-256` (HMAC-SHA256 of the raw body with the webhook secret, constant-time compare): 401 when missing or wrong. Needs `X-GitHub-Event` and `X-GitHub-Delivery` (400 otherwise). `ping` → 200 `pong`. A delivery id seen before → 200 `duplicate`, nothing done. Otherwise → 202 `queued`; the work runs in a background queue, so GitHub's 10-second timeout is never hit. Queue full → 503 (GitHub can redeliver). |
| `GET /healthz` | 200 `{"status":"ok"}` |

Events used: `pull_request_review_comment` (`created`) and `pull_request` (`closed` with `merged: true`). `installation` events are acknowledged and need no setup.

## Run it locally

Against an in-memory GitHub (nothing is sent anywhere):

```powershell
$env:PrBot__WebhookSecret = "local-secret"
$env:PrBot__UseFakeGitHub = "true"
$env:PrBot__FakeGitHubSeedPath = "tests/Sagaro.Rules.PrBot.Tests/Payloads/seed/contoso-orders.json"
dotnet run --project src/Sagaro.Rules.PrBot
```

Then `GET http://localhost:5000/healthz`, or POST a payload with a signature computed from `local-secret`. The replay tool below does that for you and shows the result.

## Replay payloads

`tests/Sagaro.Rules.PrBot.Tests/Payloads/` holds hand-made payloads that follow GitHub's documented webhook schemas (`<event>.<what>.json`), and `seed/contoso-orders.json`, the repo they refer to: PR #41 (merged, with three `.Where(...).FirstOrDefault()` suggestions by two reviewers, a plain comment and a bot's suggestion) and PR #42 (open, adding `DateTime.Now` and `string.IsNullOrWhiteSpace`).

```powershell
dotnet run --project tools/prbot-replay                       # the three flows, in order
dotnet run --project tools/prbot-replay -- ping.json installation.created.json
dotnet run --project tools/prbot-replay -- --seed my-repo.json C:\path\to\payload.json
```

It starts the real bot on an in-process test server with the fake GitHub, posts each payload with a correct signature, waits for the queue, and prints what happened. A shortened run:

```text
== 1. pull_request_review_comment.rule-command.json ===============================
alice commented on src/Contoso.Orders/Billing/InvoiceService.cs line 14 of #42:
          | /rule warn "Use IClock instead of DateTime.Now, so tests can control time."

Webhook   202 Accepted (signed, delivery 17f7b125)
Bot       Opened rule PR #43 (SR0003) from a /rule command.
Branch    sagaro-rules/SR0003-use-iclock-instead-of-datetime-now-so-te (from 7d2b4f6)
File      .sagaro/rules/SR0003-use-iclock-instead-of-datetime-now-so-te.yaml
          | id: SR0003
          | match: "System.DateTime.Now"
PR #43    feat(rules): add SR0003 Use IClock instead of DateTime.Now, so tests can control time
          | **SR0003 flags `System.DateTime.Now`** as a warning: "Use IClock instead of ..."
Reply     on review comment 1001
          | Opened #43: **SR0003** flags `DateTime.Now` as a warning. I picked `DateTime.Now`
          | because your message names `Now`; also on that line: `DateTime.Now.AddDays(30)`.
Reactions eyes, rocket
```

## Configuration

Section `PrBot` (or environment variables `PrBot__<Name>`). Secrets are never logged.

| Setting | Default | |
|---|---|---|
| `AppId` | | The GitHub App id (JWT issuer) |
| `PrivateKeyPem` / `PrivateKeyPath` | | The App's private key; the PEM text wins when both are set |
| `WebhookSecret` | | Required; the bot won't start without it |
| `BotLogin` | `sagaro-rules[bot]` | Its own login, always ignored |
| `RulesFolder` | `.sagaro/rules` | Where new rules go (repo level) |
| `BranchPrefix` | `sagaro-rules/` | |
| `MiningMinOccurrences` / `MiningMinReviewers` | `3` / `2` | When a mined fix becomes a rule PR |
| `SuggestionStorePath` | in memory | A JSON file for mined suggestions (one instance) |
| `GitHubApiUrl` | `https://api.github.com/` | For GitHub Enterprise Server |
| `UseFakeGitHub`, `FakeGitHubSeedPath` | `false` | In-memory GitHub for local runs and demos |

## How it's built

- **GitHub port** `IGitHubApi`: get a file at a ref, list a folder, get a PR, list branches by prefix, create a branch, create or update a file on a branch, open a PR, reply to a review comment, add a reaction, list a PR's review comments, list a repo's review comments since a date. Expected failures (not found, conflict, forbidden, unavailable) are values (`GitHubResult<T>`), never exceptions.
- **`GitHubRestApi`**: the real adapter on `HttpClient`. Signs an RS256 JWT with the App key (`System.Security.Cryptography`), exchanges it for an installation token, and caches the token until five minutes before it expires.
- **`FakeGitHubApi`**: GitHub in memory (branches, commit snapshots, PRs, comments), for tests, replay and local runs.
- **One contract suite** (`GitHubApiContract`) runs against the fake and against the REST adapter talking to a local REST stub (`GitHubRestStub`, an in-process `HttpMessageHandler` that speaks GitHub's JSON and status codes and checks the JWT and token). No test touches the network.
- **Mining store** `ISuggestionStore`: in memory, or a JSON file. Both pass one contract suite.
- Core does the thinking: `RuleCommandParser`, `SuggestionBlocks`, `SuggestionPairExtractor`, `RuleInference`, `SelectionGeneralizer`, `SuggestionMiner`, `RuleFileWriter`, `RuleParser`, `CompiledRuleSet`.

## Setting up a real GitHub App (not done)

> **Not done. Registering the App, creating its key and secret, and pointing a webhook at a host all need Khai's approval.** Nothing in this repo has contacted GitHub.

When approved:

1. **Create the App**: GitHub → Settings → Developer settings → GitHub Apps → New GitHub App (or under the organisation's settings). Name it *Sagaro Rules*.
2. **Webhook**: active; URL `https://<host>/api/github/webhooks`; generate a long random secret and keep it for `PrBot:WebhookSecret`.
3. **Repository permissions**: Contents: *Read and write* (branches and the rule file). Pull requests: *Read and write* (open PRs, reply to and react to review comments). Metadata: *Read-only* (required). Nothing else.
4. **Subscribe to events**: *Pull request* and *Pull request review comment*.
5. **Where it can be installed**: *Only on this account* to start.
6. **Private key**: generate one, store it in the host's secret store, and set `PrBot:PrivateKeyPem` (or a path in `PrBot:PrivateKeyPath`). Set `PrBot:AppId` to the App id shown on the App page.
7. **Install** the App on one test repository first, then use *Recent Deliveries* on the App page to check the `ping` got a 200.

### Hosting (undecided)

Any host that runs an ASP.NET Core app over HTTPS works. Options, none chosen:

- **Azure App Service**: simplest; settings and Key Vault references for the key and secret; keep *Always On* so the background queue isn't idled.
- **Azure Container Apps**: containerised and can scale to zero, but a cold start must still answer within GitHub's 10 seconds (untested); set min replicas to 1 if the in-memory stores must survive.
- **A small VM**: cheapest to reason about; you manage TLS, restarts and updates.

With more than one instance, swap the in-memory delivery store and the mining store for shared ones (both are interfaces).

## Known gaps

- Only the commented file is compiled, so types from the rest of the repo don't bind: ban patterns fall back to syntax, and inferred placeholders may be untyped (the PR says so).
- Duplicate detection reads the repo-level rules folder at the base branch, not project-level folders.
- The engine runs statement patterns now, but no replay payload covers a suggestion whose minimal change is a whole statement, so that path is untested end to end.
- Delivery ids and mined suggestions are per instance (in memory, or one JSON file).
- `ListReviewCommentsSinceAsync` is in the port for `sagaro-rules pr-scan` (batch mining); no webhook flow uses it yet.
- The REST adapter has been exercised only against the local stub, never against GitHub.
