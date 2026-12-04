import { create } from 'zustand'

type SessionState = {
  accessToken: string | null
  expiresAt: number | null
  start: (accessToken: string, expiresAt: string) => void
  end: () => void
}

/** The access token lives only in memory; the refresh token is an HttpOnly cookie the page never sees. */
export const useSessionStore = create<SessionState>()((set) => ({
  accessToken: null,
  expiresAt: null,
  start: (accessToken, expiresAt) => set({ accessToken, expiresAt: Date.parse(expiresAt) }),
  end: () => set({ accessToken: null, expiresAt: null }),
}))
