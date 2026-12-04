import type { z } from 'zod'
import type { getCurrentAdminResponse } from '@/shared/api/generated/contract.zod'

export type AdminProfile = z.infer<typeof getCurrentAdminResponse>
