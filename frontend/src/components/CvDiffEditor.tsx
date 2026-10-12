import { useEffect, useRef, useState } from 'react'
import { defaultKeymap, history, historyKeymap } from '@codemirror/commands'
import { json } from '@codemirror/lang-json'
import { bracketMatching, defaultHighlightStyle, syntaxHighlighting } from '@codemirror/language'
import { goToNextChunk, goToPreviousChunk, MergeView, unifiedMergeView } from '@codemirror/merge'
import { EditorState } from '@codemirror/state'
import { drawSelection, EditorView, highlightActiveLine, keymap, lineNumbers } from '@codemirror/view'

export type DiffMode = 'unified' | 'split'

interface Props {
  /** Base CV: the left side / deleted lines. */
  original: string
  /** Editable CV; read on mount only — remount (`key`) to replace it. */
  initialValue: string
  mode: DiffMode
  onChange: (text: string) => void
}

const editorExtensions = [
  lineNumbers(),
  drawSelection(),
  highlightActiveLine(),
  history(),
  bracketMatching(),
  keymap.of([...defaultKeymap, ...historyKeymap]),
  json(),
  syntaxHighlighting(defaultHighlightStyle, { fallback: true }),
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
