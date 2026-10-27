interface Note {
  /** Hz. */
  freq: number
  /** Seconds from the start of the sound. */
  start: number
  duration: number
}

let context: AudioContext | null = null

// Audio may be unavailable (no device, blocked by the browser); a missing sound must not break the app.
function getContext(): AudioContext | null {
  try {
    context ??= new AudioContext()
    if (context.state === 'suspended') void context.resume()
    return context
  } catch {
    return null
  }
}

function playNotes(notes: Note[], wave: OscillatorType) {
  const ctx = getContext()
  if (!ctx) return
  const now = ctx.currentTime
  for (const { freq, start, duration } of notes) {
    const osc = ctx.createOscillator()
    const gain = ctx.createGain()
    osc.type = wave
    osc.frequency.value = freq
    // Soft attack and exponential decay keep the tones gentle.
    gain.gain.setValueAtTime(0.0001, now + start)
    gain.gain.exponentialRampToValueAtTime(0.2, now + start + 0.02)
    gain.gain.exponentialRampToValueAtTime(0.0001, now + start + duration)
    osc.connect(gain).connect(ctx.destination)
    osc.start(now + start)
    osc.stop(now + start + duration)
  }
}

/** Browsers allow sound only after a user gesture, so the context is created in a click handler. */
export function primeSounds() {
  getContext()
}

/** The adaptation is done or waits for the user's approval: a bright two-note chime. */
export function playNotification() {
  playNotes(
    [
      { freq: 659.25, start: 0, duration: 0.5 },
      { freq: 987.77, start: 0.12, duration: 0.7 },
    ],
    'sine',
  )
}

/** The CV is recorded as sent: a short rising arpeggio. */
export function playSent() {
  playNotes(
    [
      { freq: 523.25, start: 0, duration: 0.25 },
      { freq: 659.25, start: 0.08, duration: 0.25 },
      { freq: 783.99, start: 0.16, duration: 0.45 },
    ],
    'triangle',
  )
}
