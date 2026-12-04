import { describe, expect, it } from 'vitest'
import { changePasswordSchema, redirectSearchSchema } from './forms'

describe('redirectSearchSchema', () => {
  it.each(['/connector', '/', '/agents?tab=pending'])('keeps the in-app path %s', (redirect) => {
    expect(redirectSearchSchema.parse({ redirect }).redirect).toBe(redirect)
  })

  it.each(['https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)'])(
    'drops the off-site destination %s',
    (redirect) => {
      expect(redirectSearchSchema.parse({ redirect }).redirect).toBeUndefined()
    },
  )

  it('ignores an unknown reason', () => {
    expect(redirectSearchSchema.parse({ reason: 'whatever' }).reason).toBeUndefined()
  })
})

describe('changePasswordSchema', () => {
  it('rejects a new password equal to the current one', () => {
    const result = changePasswordSchema.safeParse({
      currentPassword: 'the same passphrase',
      newPassword: 'the same passphrase',
      confirmPassword: 'the same passphrase',
    })

    expect(result.success).toBe(false)
    expect(result.error?.issues.map((i) => i.message)).toContain('sameAsCurrent')
  })
})
