import { useCallback, useState } from 'react'

type StorageKind = 'localStorage' | 'sessionStorage'

// Storage access may throw (private mode, blocked site data), so every call is guarded.
export function readStorage(kind: StorageKind, key: string): string | null {
  try {
    return window[kind].getItem(key)
  } catch {
    return null
  }
}

export function writeStorage(kind: StorageKind, key: string, value: string | null): void {
  try {
    if (value === null) window[kind].removeItem(key)
    else window[kind].setItem(key, value)
  } catch {
    // Not persisted; the value still lives in React state.
  }
}

/** String state mirrored to `localStorage` (`null` removes the key). */
export function useLocalStorage(key: string): [string | null, (value: string | null) => void] {
  const [value, setValue] = useState(() => readStorage('localStorage', key))
  const update = useCallback(
    (next: string | null) => {
      setValue(next)
      writeStorage('localStorage', key, next)
    },
    [key],
  )
  return [value, update]
}
