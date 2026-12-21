import { brandConfig } from '@/config/brand'
import type { AuthTokensResponse, ProblemDetailsResponse } from '@/types/api'

const ACCESS_TOKEN_KEY = 'bq_access_token'
const REFRESH_TOKEN_KEY = 'bq_refresh_token'

export class ApiError extends Error {
  public readonly status: number
  public readonly code: string
  public readonly errors?: Record<string, string[]>

  constructor(status: number, message: string, code = 'api_error', errors?: Record<string, string[]>) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
    this.errors = errors
  }
}

export const tokenStorage = {
  getAccessToken(): string | null {
    return localStorage.getItem(ACCESS_TOKEN_KEY)
  },
  getRefreshToken(): string | null {
    return localStorage.getItem(REFRESH_TOKEN_KEY)
  },
  setTokens(accessToken: string, refreshToken: string): void {
    localStorage.setItem(ACCESS_TOKEN_KEY, accessToken)
    localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken)
  },
  clear(): void {
    localStorage.removeItem(ACCESS_TOKEN_KEY)
    localStorage.removeItem(REFRESH_TOKEN_KEY)
  },
}

let inFlightRefresh: Promise<string | null> | null = null
let onSessionExpiredCallback: (() => void) | null = null

export function setOnSessionExpired(callback: () => void): void {
  onSessionExpiredCallback = callback
}

async function refreshAccessToken(): Promise<string | null> {
  if (inFlightRefresh) {
    return inFlightRefresh
  }

  const refreshToken = tokenStorage.getRefreshToken()
  if (!refreshToken) {
    return null
  }

  inFlightRefresh = (async () => {
    try {
      const response = await fetch(`${brandConfig.apiBaseUrl}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken }),
      })

      if (!response.ok) {
        tokenStorage.clear()
        onSessionExpiredCallback?.()
        return null
      }

      const data = (await response.json()) as AuthTokensResponse
      tokenStorage.setTokens(data.accessToken, data.refreshToken)
      return data.accessToken
    } catch {
      return null
    } finally {
      inFlightRefresh = null
    }
  })()

  return inFlightRefresh
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  authenticated?: boolean
  signal?: AbortSignal
  allowNotFoundBody?: boolean
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { method = 'GET', body, authenticated = true, signal, allowNotFoundBody = false } = options
  const url = `${brandConfig.apiBaseUrl}${path.startsWith('/') ? path : `/${path}`}`

  const execute = async (overrideToken?: string | null): Promise<Response> => {
    const headers = new Headers()
    if (body !== undefined && !(body instanceof FormData)) {
      headers.set('Content-Type', 'application/json')
    }

    if (authenticated) {
      const token = overrideToken !== undefined ? overrideToken : tokenStorage.getAccessToken()
      if (token) {
        headers.set('Authorization', `Bearer ${token}`)
      }
    }

    return fetch(url, {
      method,
      headers,
      body: body === undefined ? undefined : body instanceof FormData ? body : JSON.stringify(body),
      signal,
    })
  }

  let response = await execute()

  if (response.status === 401 && authenticated && tokenStorage.getRefreshToken()) {
    const newToken = await refreshAccessToken()
    if (newToken) {
      response = await execute(newToken)
    }
  }

  if (response.status === 204) {
    return undefined as T
  }

  if (allowNotFoundBody && response.status === 404) {
    return (await response.json()) as T
  }

  if (!response.ok) {
    let problem: ProblemDetailsResponse | null = null
    try {
      problem = (await response.json()) as ProblemDetailsResponse
    } catch {
      problem = null
    }

    throw new ApiError(
      response.status,
      problem?.detail || problem?.title || `HTTP ${response.status}`,
      problem?.code || 'api_error',
      problem?.errors,
    )
  }

  return (await response.json()) as T
}

export interface DownloadedBlobResult {
  blob: Blob
  fileName: string
  contentType: string
}

function parseFileNameFromContentDisposition(header: string | null, fallback: string): string {
  if (!header) return fallback
  const utf8Match = /filename\*=UTF-8''([^;\n]+)/i.exec(header)
  if (utf8Match?.[1]) {
    try {
      return decodeURIComponent(utf8Match[1])
    } catch {
      // fall through
    }
  }
  const simpleMatch = /filename="?([^";\n]+)"?/i.exec(header)
  return simpleMatch?.[1] || fallback
}

export async function apiDownloadBlob(
  path: string,
  options: {
    method?: 'GET' | 'POST'
    body?: unknown
    fallbackFileName?: string
  } = {},
): Promise<DownloadedBlobResult> {
  const { method = 'GET', body, fallbackFileName = 'download' } = options
  const url = `${brandConfig.apiBaseUrl}${path.startsWith('/') ? path : `/${path}`}`

  const execute = async (overrideToken?: string | null): Promise<Response> => {
    const headers = new Headers()
    if (body !== undefined) {
      headers.set('Content-Type', 'application/json')
    }
    const token = overrideToken !== undefined ? overrideToken : tokenStorage.getAccessToken()
    if (token) {
      headers.set('Authorization', `Bearer ${token}`)
    }

    return fetch(url, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  }

  let response = await execute()

  if (response.status === 401 && tokenStorage.getRefreshToken()) {
    const newToken = await refreshAccessToken()
    if (newToken) {
      response = await execute(newToken)
    }
  }

  if (!response.ok) {
    let problem: ProblemDetailsResponse | null = null
    try {
      problem = (await response.json()) as ProblemDetailsResponse
    } catch {
      problem = null
    }
    throw new ApiError(
      response.status,
      problem?.detail || problem?.title || `HTTP ${response.status}`,
      problem?.code || 'api_error',
      problem?.errors,
    )
  }

  const blob = await response.blob()
  const fileName = parseFileNameFromContentDisposition(
    response.headers.get('Content-Disposition'),
    fallbackFileName,
  )
  const contentType = response.headers.get('Content-Type') || blob.type || 'application/octet-stream'

  return { blob, fileName, contentType }
}

export function triggerBlobDownload(blob: Blob, fileName: string): void {
  const objectUrl = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = objectUrl
  anchor.download = fileName
  document.body.appendChild(anchor)
  anchor.click()
  anchor.remove()
  window.setTimeout(() => URL.revokeObjectURL(objectUrl), 10_000)
}

export function openBlobInNewTab(blob: Blob): void {
  const objectUrl = URL.createObjectURL(blob)
  window.open(objectUrl, '_blank', 'noopener,noreferrer')
  window.setTimeout(() => URL.revokeObjectURL(objectUrl), 60_000)
}
