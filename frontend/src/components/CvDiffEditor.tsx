import { useEffect, useRef, useState } from 'react'
import { defaultKeymap, history, historyKeymap } from '@codemirror/commands'
import { json } from '@codemirror/lang-json'
import { bracketMatching, HighlightStyle, syntaxHighlighting } from '@codemirror/language'
import { goToNextChunk, goToPreviousChunk, MergeView, unifiedMergeView } from '@codemirror/merge'
import { EditorState } from '@codemirror/state'
import { drawSelection, EditorView, highlightActiveLine, keymap, lineNumbers } from '@codemirror/view'
import { tags } from '@lezer/highlight'

export type DiffMode = 'unified' | 'split'

interface Props {
  /** Base CV: the left side / deleted lines. */
  original: string
  /** Editable CV; read on mount only — remount (`key`) to replace it. */
  initialValue: string
  mode: DiffMode
  onChange: (text: string) => void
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

/**
 * Git-style diff of two JSON documents with an editable right side (CodeMirror merge).
 * "unified": changes inline, accept/reject buttons per chunk; "split": side by side, revert arrows per chunk.
 */
export function CvDiffEditor({ original, initialValue, mode, onChange }: Props) {
  const parentRef = useRef<HTMLDivElement>(null)
  const [editor, setEditor] = useState<EditorView | null>(null)
  const onChangeRef = useRef(onChange)
  const initialValueRef = useRef(initialValue)

  useEffect(() => {
    onChangeRef.current = onChange
  })

  useEffect(() => {
    const parent = parentRef.current!
    const listener = EditorView.updateListener.of(update => {
      if (update.docChanged) onChangeRef.current(update.state.doc.toString())
    })
    const doc = initialValueRef.current

    if (mode === 'unified') {
      const view = new EditorView({
        parent,
        state: EditorState.create({
          doc,
          extensions: [
            editorExtensions,
            listener,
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
      b: { doc, extensions: [editorExtensions, listener] },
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
      <div ref={parentRef} className={`diff-host diff-${mode}`} data-testid="cv-diff-editor" />
    </div>
  )
}
