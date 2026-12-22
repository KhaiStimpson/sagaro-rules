/*
 * Realistic fixtures for the mock host, modelled on `samples/` (Contoso.Orders with the
 * IsBlank() wrapper, DateTime.Now and new HttpClient()) plus two made-up neighbour projects so
 * counts span several files and projects.
 */
import type {
  Evidence,
  PreviewMatch,
  ProjectInfo,
  RuleSummary,
  StoreInfo,
  Suggestion,
  WorkspaceLoadedParams,
} from "../protocol/types";

export const ROOT = "C:/src/contoso";

export const PROJECTS: ProjectInfo[] = [
  { name: "Contoso.Orders", path: `${ROOT}/Contoso.Orders/Contoso.Orders.csproj` },
  { name: "Contoso.Billing", path: `${ROOT}/Contoso.Billing/Contoso.Billing.csproj` },
  { name: "Contoso.Domain", path: `${ROOT}/Contoso.Domain/Contoso.Domain.csproj` },
];

/** A matched site: where, the line, and what each placeholder bound to (in pattern order). */
export type Site = {
  project: string;
  file: string;
  line: number;
  lineText: string;
  text: string;
  args: string[];
};

function site(
  project: string,
  file: string,
  line: number,
  lineText: string,
  text: string,
  args: string[] = [],
): Site {
  return { project, file: `${ROOT}/${project}/${file}`, line, lineText, text, args };
}

export const IS_NULL_OR_WHITE_SPACE: Site[] = [
  site(
    "Contoso.Orders",
    "OrderService.cs",
    8,
    "        if (string.IsNullOrWhiteSpace(customerName))",
    "string.IsNullOrWhiteSpace(customerName)",
    ["customerName"],
  ),
  site(
    "Contoso.Orders",
    "OrderService.cs",
    11,
    "        if (String.IsNullOrWhiteSpace(reference))",
    "String.IsNullOrWhiteSpace(reference)",
    ["reference"],
  ),
  site(
    "Contoso.Orders",
    "OrderService.cs",
    19,
    '        if (System.String.IsNullOrWhiteSpace(trackingCode?.Trim() ?? ""))',
    'System.String.IsNullOrWhiteSpace(trackingCode?.Trim() ?? "")',
    ['(trackingCode?.Trim() ?? "")'],
  ),
  site(
    "Contoso.Orders",
    "CustomerValidator.cs",
    8,
    '        if (IsNullOrWhiteSpace(email)) yield return "Email is required";',
    "IsNullOrWhiteSpace(email)",
    ["email"],
  ),
  site(
    "Contoso.Orders",
    "CustomerValidator.cs",
    9,
    '        if (IsNullOrWhiteSpace(phone)) yield return "Phone is required";',
    "IsNullOrWhiteSpace(phone)",
    ["phone"],
  ),
  site(
    "Contoso.Billing",
    "InvoiceService.cs",
    23,
    "        if (string.IsNullOrWhiteSpace(invoice.PurchaseOrder))",
    "string.IsNullOrWhiteSpace(invoice.PurchaseOrder)",
    ["invoice.PurchaseOrder"],
  ),
  site(
    "Contoso.Billing",
    "InvoiceService.cs",
    41,
    "            .Where(line => !string.IsNullOrWhiteSpace(line.Description))",
    "string.IsNullOrWhiteSpace(line.Description)",
    ["line.Description"],
  ),
];

export const DATETIME_NOW: Site[] = [
  site(
    "Contoso.Orders",
    "OrderService.cs",
    14,
    "        return new Order(customerName.Trim(), reference, DateTime.Now);",
    "DateTime.Now",
  ),
  site("Contoso.Billing", "InvoiceService.cs", 17, "        var issued = DateTime.Now;", "DateTime.Now"),
  site(
    "Contoso.Billing",
    "ReminderJob.cs",
    12,
    "        if (invoice.DueAt < DateTime.Now.AddDays(-7))",
    "DateTime.Now",
  ),
  site(
    "Contoso.Billing",
    "ReminderJob.cs",
    30,
    '        _log.LogInformation("Reminders sent at {Time}", System.DateTime.Now);',
    "System.DateTime.Now",
  ),
];

export const NEW_HTTP_CLIENT: Site[] = [
  site(
    "Contoso.Orders",
    "OrderService.cs",
    22,
    "        using var client = new HttpClient();",
    "new HttpClient()",
  ),
  site(
    "Contoso.Billing",
    "PaymentGateway.cs",
    15,
    "    private readonly HttpClient _http = new HttpClient();",
    "new HttpClient()",
  ),
];

/** Many sites, to show the truncation message. */
export const TO_STRING: Site[] = Array.from({ length: 240 }, (_, i) =>
  site(
    i % 3 === 0 ? "Contoso.Orders" : i % 3 === 1 ? "Contoso.Billing" : "Contoso.Domain",
    `Generated/Model${Math.floor(i / 8)}.cs`,
    10 + (i % 8) * 4,
    `        Values.Add(field${i}.ToString());`,
    `field${i}.ToString()`,
    [`field${i}`],
  ),
);

export function toMatch(s: Site, replacement?: string): PreviewMatch {
  const character = Math.max(0, s.lineText.indexOf(s.text));
  const m: PreviewMatch = {
    path: s.file,
    project: s.project,
    range: {
      start: { line: s.line, character },
      end: { line: s.line, character: character + s.text.length },
    },
    text: s.text,
    lineText: s.lineText,
  };
  if (replacement !== undefined) m.replacement = replacement;
  return m;
}

function evidence(s: Site): Evidence {
  const { path, range, text } = toMatch(s);
  return { path, range, text };
}

export const SUGGESTIONS: Suggestion[] = [
  {
    id: "unusedWrapper:Contoso.Orders.Extensions.StringExtensions.IsBlank",
    kind: "unusedWrapper",
    title: "Use IsBlank() instead of string.IsNullOrWhiteSpace",
    explanation:
      "StringExtensions.IsBlank() only wraps string.IsNullOrWhiteSpace, yet 7 places still call string.IsNullOrWhiteSpace directly.",
    count: 7,
    evidence: IS_NULL_OR_WHITE_SPACE.map(evidence),
    draft: {
      title: "Use IsBlank() instead of string.IsNullOrWhiteSpace",
      severity: "warning",
      message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace",
      match: "string.IsNullOrWhiteSpace($value:string$)",
      replace: "$value$.IsBlank()",
      usings: ["Contoso.Orders.Extensions"],
      examples: { bad: "if (string.IsNullOrWhiteSpace(name)) return;", good: "if (name.IsBlank()) return;" },
    },
  },
  {
    id: "inconsistency:System.DateTime.Now",
    kind: "inconsistency",
    title: "Use DateTime.UtcNow, not DateTime.Now",
    explanation: "46 of 50 reads of the current time (92%) use DateTime.UtcNow. These 4 use DateTime.Now.",
    count: 4,
    evidence: DATETIME_NOW.map(evidence),
    draft: {
      title: "Use DateTime.UtcNow, not DateTime.Now",
      severity: "warning",
      message: "Use DateTime.UtcNow so times are comparable across servers",
      match: "System.DateTime.Now",
      replace: "System.DateTime.UtcNow",
    },
  },
  {
    id: "knownFootgun:new-HttpClient",
    kind: "knownFootgun",
    title: "Don't new up HttpClient",
    explanation:
      "2 places create an HttpClient directly, which can exhaust sockets under load. Inject IHttpClientFactory instead.",
    count: 2,
    evidence: NEW_HTTP_CLIENT.map(evidence),
    draft: {
      title: "Don't new up HttpClient",
      severity: "error",
      message: "Inject IHttpClientFactory instead of new HttpClient() (socket exhaustion)",
      match: "new System.Net.Http.HttpClient()",
    },
  },
  {
    id: "layerLeak:Contoso.Domain:Microsoft.EntityFrameworkCore",
    kind: "layerLeak",
    title: "Keep EF Core out of Contoso.Domain",
    explanation:
      "Contoso.Domain uses Microsoft.EntityFrameworkCore in only 2 of its 38 files, which looks like a leak rather than a design.",
    count: 2,
    evidence: [
      {
        path: `${ROOT}/Contoso.Domain/Customer.cs`,
        range: { start: { line: 2, character: 0 }, end: { line: 2, character: 34 } },
        text: "using Microsoft.EntityFrameworkCore;",
      },
      {
        path: `${ROOT}/Contoso.Domain/OrderLine.cs`,
        range: { start: { line: 14, character: 4 }, end: { line: 14, character: 22 } },
        text: "[Owned]",
      },
    ],
    draft: {
      title: "Keep EF Core out of Contoso.Domain",
      severity: "error",
      message: "Contoso.Domain must not depend on EF Core",
      forbid: { namespaces: ["Microsoft.EntityFrameworkCore"] },
      scope: { projects: ["Contoso.Domain*"] },
    },
  },
];

/** The user store (`~/.sagaro`) the mock host reports, and this repo's key in it. */
export const STORE: StoreInfo = {
  home: "C:/Users/dev/.sagaro",
  repoKey: "github.com/contoso/orders",
  repoRoot: ROOT,
};

const STORE_REPO = `${STORE.home}/repos/${STORE.repoKey}`;
const PACK_RULES = "C:/Users/dev/.nuget/packages/contoso.rules/1.2.0/sagaro/rules";
const ALL_PROJECTS = PROJECTS.map((p) => p.name);

export const RULES: RuleSummary[] = [
  {
    id: "SR0002",
    title: "Don't use DateTime.Now",
    severity: "warning",
    path: `${ROOT}/.sagaro/rules/SR0002-no-datetime-now.yaml`,
    layer: "repo",
    enabled: true,
    kind: "match",
    projects: ALL_PROJECTS,
    overriddenBy: [],
  },
  {
    id: "SR0003",
    title: "Don't new up HttpClient",
    severity: "error",
    path: `${ROOT}/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml`,
    layer: "project",
    enabled: true,
    kind: "match",
    projects: ["Contoso.Orders"],
    overriddenBy: [],
  },
  {
    id: "SR4001",
    title: "Use IClock.Now instead of DateTime.UtcNow",
    severity: "warning",
    path: `${STORE_REPO}/rules/SR4001-use-iclock-now.yaml`,
    layer: "userRepo",
    enabled: true,
    kind: "match",
    projects: ALL_PROJECTS,
    overriddenBy: [],
  },
  {
    id: "SR4002",
    title: "Don't use Thread.Sleep",
    severity: "info",
    path: `${STORE.home}/global/rules/SR4002-no-thread-sleep.yaml`,
    layer: "global",
    enabled: true,
    kind: "match",
    projects: ALL_PROJECTS,
    overriddenBy: [],
  },
  {
    id: "SR4003",
    title: "Don't new up HttpClient",
    severity: "error",
    path: `${STORE.home}/global/rules/SR4003-no-new-httpclient.yaml`,
    layer: "global",
    enabled: true,
    kind: "match",
    projects: [],
    overriddenBy: [],
    shadowedBy: `${ROOT}/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml`,
  },
  {
    id: "SR4004",
    title: "Invoices take an IClock",
    severity: "warning",
    path: `${STORE_REPO}/projects/Contoso.Billing/rules/SR4004-invoices-take-iclock.yaml`,
    layer: "userProject",
    enabled: true,
    kind: "require",
    projects: ["Contoso.Billing"],
    overriddenBy: [],
  },
  {
    id: "SR5001",
    title: "Don't block on async code",
    severity: "warning",
    path: `${PACK_RULES}/SR5001-no-sync-over-async.yaml`,
    layer: "pack",
    pack: "Contoso.Rules",
    enabled: true,
    kind: "match",
    projects: ALL_PROJECTS,
    overriddenBy: [],
  },
  {
    id: "SR5002",
    title: "Don't write to the console",
    severity: "warning",
    path: `${PACK_RULES}/SR5002-no-console-writeline.yaml`,
    layer: "pack",
    pack: "Contoso.Rules",
    enabled: true,
    kind: "match",
    projects: ALL_PROJECTS,
    overriddenBy: [],
  },
  {
    id: "SR5002",
    title: "SR5002",
    severity: "warning",
    path: `${ROOT}/.sagaro/rules/SR5002-on.yaml`,
    layer: "repo",
    enabled: true,
    kind: "match",
    projects: [],
    overriddenBy: [],
    turnsOn: `${PACK_RULES}/SR5002-no-console-writeline.yaml`,
  },
];

/** What a v1 server lists: no store rules. */
export const REPO_RULES: RuleSummary[] = RULES.filter((r) => r.layer === "repo" || r.layer === "project");

export const WORKSPACE_LOADED: WorkspaceLoadedParams = {
  workspace: `${ROOT}/Contoso.sln`,
  projectCount: 3,
  documentCount: 64,
  loadMs: 1250,
  diagnostics: [],
  store: STORE,
};
