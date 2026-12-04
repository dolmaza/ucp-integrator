import { useNavigate } from '@tanstack/react-router'
import { useSignOut } from '../api/authQueries'

export function useSignOutAndLeave() {
  const navigate = useNavigate()
  const signOut = useSignOut()
  return {
    signOut: () => signOut.mutate(undefined, { onSettled: () => void navigate({ to: '/login' }) }),
    isSigningOut: signOut.isPending,
  }
}
