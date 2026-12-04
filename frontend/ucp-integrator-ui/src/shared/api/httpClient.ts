import { env } from '@/shared/config/env'

export class HttpError extends Error {
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'HttpError'
    this.status = status
  }
}

export async function http(path: string, init?: RequestInit): Promise<Response> {
  const response = await fetch(new URL(path, env.VITE_API_URL), init)
  if (!response.ok) throw new HttpError(response.status, response.statusText)
  return response
}
