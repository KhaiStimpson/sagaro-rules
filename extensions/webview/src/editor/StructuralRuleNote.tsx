import type { KeptFields } from "./ruleForm";

export type StructuralRuleNoteProps = {
  kept: KeptFields;
};

/** `require` and `forbid` rules have no pattern; say what the rule does instead. */
export function StructuralRuleNote({ kept }: StructuralRuleNoteProps) {
  if (kept.forbid) {
    return (
      <div class="g-callout callout">
        <p class="callout-title">Layer rule</p>
        <p>
          Reports any use of{" "}
          {kept.forbid.namespaces.map((ns, i) => (
            <span key={ns}>
              {i > 0 ? ", " : ""}
              <code class="g-mono">{ns}</code>
            </span>
          ))}{" "}
          in the projects and files its scope covers. Set the scope below.
        </p>
      </div>
    );
  }
  const req = kept.require;
  if (!req) return null;
  return (
    <div class="g-callout callout">
      <p class="callout-title">“Must have” rule</p>
      <p>
        Every {req.on}
        {req.derivesFrom ? (
          <>
            {" "}
            deriving from <code class="g-mono">{req.derivesFrom}</code>
          </>
        ) : null}
        {req.withAttribute ? (
          <>
            {" "}
            with <code class="g-mono">[{req.withAttribute}]</code>
          </>
        ) : null}{" "}
        must carry one of: {(req.anyAttribute ?? []).join(", ") || "the listed attributes"}.
      </p>
    </div>
  );
}
