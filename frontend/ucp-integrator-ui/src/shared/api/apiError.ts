import { z } from 'zod'

const problemSchema = z.object({ title: z.string().nullish(), code: z.string().nullish() })

export class ApiError extends Error {
  readonly status: number
  readonly code: string | null

  constructor(status: number, code: string | null, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
  }

  /** Status 0: the request never got an HTTP answer (offline, DNS, CORS, gateway down). */
  static network(cause: unknown) {
    return Object.assign(new ApiError(0, null, 'Network request failed'), { cause })
  }

  static async fromResponse(response: Response) {
    const body: unknown = await response.json().catch(() => null)
    const problem = problemSchema.safeParse(body)
    const code = problem.success ? (problem.data.code ?? null) : null
    const title = problem.success ? (problem.data.title ?? response.statusText) : response.statusText
    return new ApiError(response.status, code, title)
  }
}

export function isApiError(error: unknown, status?: number): error is ApiError {
  return error instanceof ApiError && (status === undefined || error.status === status)
}
