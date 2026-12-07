import { apiRequest } from '@/shared/api/httpClient'
import {
  beginTwoFactorSetupResponse,
  changePasswordResponse,
  disableTwoFactorResponse,
  enableTwoFactorResponse,
  getCurrentAdminResponse,
  loginResponse,
} from '@/shared/api/generated/contract.zod'

/** `code` is sent only once the gateway has asked for it: the authenticator's digits, or a recovery code. */
export const signIn = (email: string, password: string, code?: string) =>
  apiRequest('/admin/auth/login', {
    method: 'POST',
    body: code ? { email, password, code } : { email, password },
    schema: loginResponse,
    anonymous: true,
  })

export const beginTwoStepSetup = () =>
  apiRequest('/admin/auth/two-factor/setup', { method: 'POST', schema: beginTwoFactorSetupResponse })

export const enableTwoStep = (code: string) =>
  apiRequest('/admin/auth/two-factor/enable', { method: 'POST', body: { code }, schema: enableTwoFactorResponse })

export const disableTwoStep = (password: string) =>
  apiRequest('/admin/auth/two-factor/disable', { method: 'POST', body: { password }, schema: disableTwoFactorResponse })

export const signOut = () => apiRequest('/admin/auth/logout', { method: 'POST', anonymous: true })

export const changePassword = (currentPassword: string, newPassword: string) =>
  apiRequest('/admin/auth/change-password', {
    method: 'POST',
    body: { currentPassword, newPassword },
    schema: changePasswordResponse,
  })

export const fetchCurrentAdmin = (signal?: AbortSignal) =>
  apiRequest('/admin/auth/me', { schema: getCurrentAdminResponse, signal })
