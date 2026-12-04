// Pure conversions between what the Display inspector shows ({name}) and what the host stores
// ({{ vars.name }}). A script has no name: {script} is stored as {{ script }}.

const NAME = '[a-z][a-z0-9_]*';
const SCRIPT = 'script';

export type DisplaySegment =
  | { readonly kind: 'text'; readonly text: string }
  | { readonly kind: 'chip'; readonly name: string };

/** The open brace before the caret and what was typed after it. */
export interface VariableQuery {
  readonly start: number;
  readonly query: string;
}

// A chip is a closed {name}. A doubled brace ({{a}}) is not one, so a stored template stays intact.
function editorChips(): RegExp {
  return new RegExp(`(?<!\\{)\\{(${NAME})\\}(?!\\})`, 'g');
}

/** What the host stored, as the inspector shows it. Anything that is not a variable or {{ script }} stays as is. */
export function storedToEditor(stored: string): string {
  const pattern = new RegExp(`\\{\\{\\s*(?:vars\\.(${NAME})|(${SCRIPT}))\\s*\\}\\}`, 'g');
  return stored.replace(pattern, (match: string, name: string | undefined, script: string | undefined) => {
    if (script) {
      return `{${SCRIPT}}`;
    }
    // {{ vars.script }} is a variable called script, and {script} would come back as the script slot.
    return name === SCRIPT ? match : `{${name}}`;
  });
}

/** What the inspector shows, as the host stores it. Loose braces are left alone. */
export function editorToStored(text: string): string {
  return text.replace(editorChips(), (_match: string, name: string) =>
    name === SCRIPT ? `{{ ${SCRIPT} }}` : `{{ vars.${name} }}`);
}

/** The text cut into plain parts and chips, in order, to draw the chips. */
export function splitSegments(text: string): DisplaySegment[] {
  const segments: DisplaySegment[] = [];
  let last = 0;
  for (const match of text.matchAll(editorChips())) {
    if (match.index > last) {
      segments.push({ kind: 'text', text: text.slice(last, match.index) });
    }
    segments.push({ kind: 'chip', name: match[1] });
    last = match.index + match[0].length;
  }
  if (last < text.length) {
    segments.push({ kind: 'text', text: text.slice(last) });
  }
  return segments;
}

/** Whether the caret sits right after an open {name (no closing brace yet): then the variable picker is open. */
export function findVariableQuery(text: string, caret: number): VariableQuery | null {
  const match = /\{([a-z0-9_]*)$/.exec(text.slice(0, caret));
  return match ? { start: match.index, query: match[1] } : null;
}

/** Replaces the open {query with the closed chip of the chosen variable and returns where the caret goes. */
export function applyVariableChoice(
  text: string,
  open: VariableQuery,
  name: string,
): { text: string; caret: number } {
  const chip = `{${name}}`;
  return {
    text: text.slice(0, open.start) + chip + text.slice(open.start + 1 + open.query.length),
    caret: open.start + chip.length,
  };
}
