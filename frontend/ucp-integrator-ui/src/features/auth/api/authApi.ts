import { apiRequest } from '@/shared/api/httpClient'
import { changePasswordResponse, getCurrentAdminResponse, loginResponse } from '@/shared/api/generated/contract.zod'

export const signIn = (email: string, password: string) =>
  apiRequest('/admin/auth/login', { method: 'POST', body: { email, password }, schema: loginResponse, anonymous: true })

export const signOut = () => apiRequest('/admin/auth/logout', { method: 'POST', anonymous: true })

export const changePassword = (currentPassword: string, newPassword: string) =>
  apiRequest('/admin/auth/change-password', {
    method: 'POST',
    body: { currentPassword, newPassword },
    schema: changePasswordResponse,
  })

export const fetchCurrentAdmin = (signal?: AbortSignal) =>
  apiRequest('/admin/auth/me', { schema: getCurrentAdminResponse, signal })
