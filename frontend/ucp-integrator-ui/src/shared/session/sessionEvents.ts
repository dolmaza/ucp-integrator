const sessionLostListeners = new Set<() => void>()

/** Subscribes to the end of a live session that could not be renewed. Returns the unsubscribe. */
export function onSessionLost(listener: () => void): () => void {
  sessionLostListeners.add(listener)
  return () => sessionLostListeners.delete(listener)
}

export function notifySessionLost() {
  sessionLostListeners.forEach((listener) => listener())
}
