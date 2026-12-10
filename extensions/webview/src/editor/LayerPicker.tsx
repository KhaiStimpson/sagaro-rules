import type { ProjectInfo } from "../bridge/messages";
import type { RuleLayer } from "../protocol/types";
import { isProjectLayer } from "../protocol/types";
import { LAYER_TEXT, PICKER_ORDER } from "../ui/layers";

export type LayerPickerProps = {
  /** Prefix for element ids (the editor's useId). */
  id: string;
  layer: RuleLayer;
  projectPath: string;
  projects: readonly ProjectInfo[];
  /** The layers the server offers (`capabilities.layers`). */
  layers: readonly RuleLayer[];
  /** True when the server offers the user store: show every layer with a hint. */
  storeLayers: boolean;
  projectError?: string | undefined;
  onLayer: (layer: RuleLayer) => void;
  onProject: (projectPath: string) => void;
};

/**
 * "Applies to": where the rule file goes. Against a v1 server (or with the store off) it is the
 * repo/project switch; with the user store it lists every layer with a one-line hint. The project
 * picker shows for the layers that need one (project, user project).
 */
export function LayerPicker(props: LayerPickerProps) {
  const { id, layer, projectPath, projects, layers, storeLayers, projectError, onLayer, onProject } = props;
  const choose = (next: RuleLayer) => {
    onLayer(next);
    if (isProjectLayer(next) && !projectPath && projects[0]) onProject(projects[0].path);
  };
  // The current layer is always offered, so editing a rule never loses where it lives.
  const offered = PICKER_ORDER.filter((l) => l === layer || layers.includes(l));

  const projectPicker = isProjectLayer(layer) ? (
    <>
      <label class="g-sr-only" for={`${id}-projectPath`}>
        Project
      </label>
      <select
        id={`${id}-projectPath`}
        class="g-field"
        value={projectPath}
        onChange={(e) => onProject(e.currentTarget.value)}
        aria-invalid={projectError ? true : undefined}
      >
        {projects.length === 0 ? <option value="">No projects loaded</option> : null}
        {projects.map((p) => (
          <option key={p.path} value={p.path}>
            {p.name}
          </option>
        ))}
      </select>
    </>
  ) : null;

  const error = projectError ? (
    <p class="field-error">
      <span class="g-sev g-sev--crit">Error</span> {projectError}
    </p>
  ) : null;

  if (!storeLayers) {
    return (
      <div class="field grow">
        <span class="label" id={`${id}-layer`}>
          Applies to
        </span>
        <div class="layer-row">
          <div class="g-seg" role="group" aria-labelledby={`${id}-layer`}>
            <button type="button" aria-pressed={layer === "repo"} onClick={() => choose("repo")}>
              Whole repo
            </button>
            <button type="button" aria-pressed={layer === "project"} onClick={() => choose("project")}>
              One project
            </button>
          </div>
          {projectPicker}
        </div>
        {error}
      </div>
    );
  }

  return (
    <fieldset class="field layer-field">
      <legend class="label">Applies to</legend>
      <div class="layer-choices">
        {offered.map((l) => (
          <div class="layer-choice" key={l}>
            <input
              type="radio"
              id={`${id}-layer-${l}`}
              name={`${id}-layer`}
              value={l}
              checked={layer === l}
              onChange={() => choose(l)}
              aria-describedby={`${id}-layer-${l}-hint`}
            />
            <label for={`${id}-layer-${l}`}>{LAYER_TEXT[l].label}</label>
            <span id={`${id}-layer-${l}-hint`} class="hint">
              {LAYER_TEXT[l].hint}
            </span>
          </div>
        ))}
      </div>
      {projectPicker ? <div class="layer-row">{projectPicker}</div> : null}
      {error}
    </fieldset>
  );
}
