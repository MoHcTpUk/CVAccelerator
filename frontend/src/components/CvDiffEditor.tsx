import { useEffect, useRef, useState } from 'react'
import { defaultKeymap, history, historyKeymap } from '@codemirror/commands'
import { json } from '@codemirror/lang-json'
import { bracketMatching, HighlightStyle, syntaxHighlighting } from '@codemirror/language'
import { goToNextChunk, goToPreviousChunk, MergeView, unifiedMergeView } from '@codemirror/merge'
import { EditorState } from '@codemirror/state'
import {
  Decoration,
  type DecorationSet,
  drawSelection,
  EditorView,
  highlightActiveLine,
  keymap,
  lineNumbers,
  MatchDecorator,
  ViewPlugin,
  type ViewUpdate,
} from '@codemirror/view'
import { tags } from '@lezer/highlight'
import { termsPattern } from '../lib/skillSelection'

export type DiffMode = 'unified' | 'split'

interface Props {
  /** Base CV: the left side / deleted lines. */
  original: string
  /** Editable CV; read on mount only — remount (`key`) to replace it. */
  initialValue: string
  mode: DiffMode
  onChange: (text: string) => void
  /** Terms highlighted in the editable CV as the user types (unselected vacancy skills); read on mount only. */
  highlightTerms?: string[]
}

const darkTheme = EditorView.theme(
  {
    '&': { color: 'var(--text)', backgroundColor: 'var(--surface)' },
    '.cm-content': { caretColor: 'var(--text)' },
    '.cm-cursor, .cm-dropCursor': { borderLeftColor: 'var(--text)' },
    '&.cm-focused .cm-selectionBackground, .cm-selectionBackground, .cm-content ::selection': {
      backgroundColor: 'rgba(56, 139, 253, 0.3)',
    },
    '.cm-activeLine': { backgroundColor: 'rgba(110, 118, 129, 0.1)' },
    '.cm-gutters': { backgroundColor: 'var(--surface)', color: 'var(--muted)', borderRight: '1px solid var(--border)' },
    '.cm-activeLineGutter': { backgroundColor: 'rgba(110, 118, 129, 0.1)', color: 'var(--text)' },
    '&.cm-focused .cm-matchingBracket': { backgroundColor: 'rgba(63, 185, 80, 0.25)' },
  },
  { dark: true },
)

const darkHighlight = HighlightStyle.define([
  { tag: tags.propertyName, color: '#7ee787' },
  { tag: tags.string, color: '#a5d6ff' },
  { tag: tags.number, color: '#79c0ff' },
  { tag: [tags.bool, tags.null], color: '#ff7b72' },
  { tag: tags.punctuation, color: '#8b949e' },
])

const editorExtensions = [
  darkTheme,
  lineNumbers(),
  drawSelection(),
  highlightActiveLine(),
  history(),
  bracketMatching(),
  keymap.of([...defaultKeymap, ...historyKeymap]),
  json(),
  syntaxHighlighting(darkHighlight),
  EditorView.lineWrapping,
]

const violationMark = Decoration.mark({ class: 'cm-skill-violation', attributes: { title: 'Неотмеченный навык вакансии' } })

/** Marks every whole-word match of `terms`; the marks follow the edits. Nothing without terms. */
function highlightTermsExtension(terms: string[]) {
  const pattern = termsPattern(terms)
  if (!pattern) return []
  const decorator = new MatchDecorator({ regexp: pattern, decoration: violationMark })
  return ViewPlugin.fromClass(
    class {
      decorations: DecorationSet
      constructor(view: EditorView) {
        this.decorations = decorator.createDeco(view)
      }
      update(update: ViewUpdate) {
        this.decorations = decorator.updateDeco(update, this.decorations)
      }
    },
    { decorations: v => v.decorations },
  )
}

/**
 * Git-style diff of two JSON documents with an editable right side (CodeMirror merge).
 * "unified": changes inline, accept/reject buttons per chunk; "split": side by side, revert arrows per chunk.
 */
export function CvDiffEditor({ original, initialValue, mode, onChange, highlightTerms = [] }: Props) {
  const parentRef = useRef<HTMLDivElement>(null)
  const [editor, setEditor] = useState<EditorView | null>(null)
  const onChangeRef = useRef(onChange)
  const initialValueRef = useRef(initialValue)
  const highlightRef = useRef(highlightTerms)

  useEffect(() => {
    onChangeRef.current = onChange
  })

  useEffect(() => {
    const parent = parentRef.current!
    const listener = EditorView.updateListener.of(update => {
      if (update.docChanged) onChangeRef.current(update.state.doc.toString())
    })
    const doc = initialValueRef.current
    const highlight = highlightTermsExtension(highlightRef.current)

    if (mode === 'unified') {
      const view = new EditorView({
        parent,
        state: EditorState.create({
          doc,
          extensions: [
            editorExtensions,
            listener,
            highlight,
            unifiedMergeView({ original, mergeControls: true, highlightChanges: true, gutter: true }),
          ],
        }),
      })
      // oxlint-disable-next-line react/set-state-in-effect
      setEditor(view)
      return () => view.destroy()
    }

    const merge = new MergeView({
      parent,
      a: { doc: original, extensions: [editorExtensions, EditorState.readOnly.of(true), EditorView.editable.of(false)] },
      b: { doc, extensions: [editorExtensions, listener, highlight] },
      revertControls: 'a-to-b',
      highlightChanges: true,
      gutter: true,
    })
    // oxlint-disable-next-line react/set-state-in-effect
    setEditor(merge.b)
    return () => merge.destroy()
  }, [original, mode])

  const go = (command: typeof goToNextChunk) => {
    if (!editor) return
    command({ state: editor.state, dispatch: tr => editor.dispatch(tr) })
    editor.focus()
  }

  return (
    <div className="diff-editor">
      <div className="diff-nav">
        <button type="button" className="button secondary" onClick={() => go(goToPreviousChunk)}>
          ↑ Предыдущее изменение
        </button>
        <button type="button" className="button secondary" onClick={() => go(goToNextChunk)}>
          ↓ Следующее изменение
        </button>
      </div>
      <div ref={parentRef} className={`diff-host diff-${mode}`} />
    </div>
  )
}
