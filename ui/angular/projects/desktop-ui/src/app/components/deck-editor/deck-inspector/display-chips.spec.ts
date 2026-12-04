import {
  applyVariableChoice,
  editorToStored,
  findVariableQuery,
  splitSegments,
  storedToEditor,
} from './display-chips';

describe('display chips', () => {
  describe('editorToStored', () => {
    it('turns {name} into {{ vars.name }}', () => {
      expect(editorToStored('{spotify_volume}')).toBe('{{ vars.spotify_volume }}');
    });

    it('converts every chip of a text mixed with plain words', () => {
      expect(editorToStored('Ahora: {artist} · {album_2}!')).toBe('Ahora: {{ vars.artist }} · {{ vars.album_2 }}!');
    });

    it('saves {script} as {{ script }}', () => {
      expect(editorToStored('{script}')).toBe('{{ script }}');
    });

    it('leaves loose braces and things that are not a variable name alone', () => {
      for (const text of ['{', '}', '{}', '{ a }', '{A}', '{1a}', 'a { b', '{{a}}', '{{ vars.a }}']) {
        expect(editorToStored(text)).toBe(text);
      }
    });
  });

  describe('storedToEditor', () => {
    it('turns {{ vars.name }} into {name}, with or without spaces', () => {
      expect(storedToEditor('{{ vars.a }} y {{vars.b}}')).toBe('{a} y {b}');
    });

    it('shows {{ script }} as {script}', () => {
      expect(storedToEditor('{{ script }}')).toBe('{script}');
    });

    it('leaves other templates and a variable named script alone', () => {
      expect(storedToEditor('{{ time }} {{ vars.script }} plain')).toBe('{{ time }} {{ vars.script }} plain');
    });
  });

  it('round trips what the host stores', () => {
    for (const stored of ['{{ vars.a }}', 'x {{ vars.a }} · {{ vars.b_1 }}', '{{ script }}', 'no variables', '', '{{ time }}']) {
      expect(editorToStored(storedToEditor(stored))).toBe(stored);
    }
  });

  describe('splitSegments', () => {
    it('splits a text into plain parts and chips, in order', () => {
      expect(splitSegments('a {x} b {y}')).toEqual([
        { kind: 'text', text: 'a ' },
        { kind: 'chip', name: 'x' },
        { kind: 'text', text: ' b ' },
        { kind: 'chip', name: 'y' },
      ]);
    });

    it('returns no segments for an empty text', () => {
      expect(splitSegments('')).toEqual([]);
    });

    it('keeps a loose brace as plain text', () => {
      expect(splitSegments('{ a')).toEqual([{ kind: 'text', text: '{ a' }]);
    });
  });

  describe('findVariableQuery', () => {
    it('finds the open brace just before the caret and the letters typed after it', () => {
      expect(findVariableQuery('hola {spo', 9)).toEqual({ start: 5, query: 'spo' });
      expect(findVariableQuery('{', 1)).toEqual({ start: 0, query: '' });
    });

    it('finds nothing when the brace is already closed, or there is none', () => {
      expect(findVariableQuery('{a}', 3)).toBeNull();
      expect(findVariableQuery('hola', 4)).toBeNull();
      expect(findVariableQuery('{a b', 4)).toBeNull();
    });

    it('only looks at the text before the caret', () => {
      expect(findVariableQuery('{ab} {c', 2)).toEqual({ start: 0, query: 'a' });
    });
  });

  describe('applyVariableChoice', () => {
    it('replaces the open brace and what was typed with the closed chip and puts the caret after it', () => {
      expect(applyVariableChoice('hola {sp', { start: 5, query: 'sp' }, 'spotify_volume'))
        .toEqual({ text: 'hola {spotify_volume}', caret: 21 });
    });

    it('keeps the text that follows the caret', () => {
      expect(applyVariableChoice('{ab} fin', { start: 0, query: 'a' }, 'abc'))
        .toEqual({ text: '{abc}b} fin', caret: 5 });
    });
  });
});
