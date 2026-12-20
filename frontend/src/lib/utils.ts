import { clsx, type ClassValue } from 'clsx'
import { twMerge } from 'tailwind-merge'

export function cn(...inputs: ClassValue[]): string {
  return twMerge(clsx(inputs))
}

export function formatDate(isoUtc: string | null | undefined, locale: 'tr' | 'en'): string {
  if (!isoUtc) return '—'
  const date = new Date(isoUtc)
  if (Number.isNaN(date.getTime())) return '—'
  return new Intl.DateTimeFormat(locale === 'tr' ? 'tr-TR' : 'en-US', {
    year: 'numeric',
    month: 'short',
    day: '2-digit',
  }).format(date)
}

export function formatDateTime(isoUtc: string | null | undefined, locale: 'tr' | 'en'): string {
  if (!isoUtc) return '—'
  const date = new Date(isoUtc)
  if (Number.isNaN(date.getTime())) return '—'
  return new Intl.DateTimeFormat(locale === 'tr' ? 'tr-TR' : 'en-US', {
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  }).format(date)
}

export function humanizeKey(key: string): string {
  return key
    .replace(/[_-]+/g, ' ')
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .replace(/^./, (c) => c.toUpperCase())
}

export function extractVerificationCodeFromScan(rawValue: string): string {
  const trimmed = rawValue.trim()
  try {
    const url = new URL(trimmed)
    const segments = url.pathname.split('/').filter(Boolean)
    const verifyIdx = segments.findIndex((s) => s.toLowerCase() === 'verify')
    if (verifyIdx >= 0 && segments[verifyIdx + 1]) {
      return decodeURIComponent(segments[verifyIdx + 1] ?? '').toUpperCase()
    }
    const lastSegment = segments[segments.length - 1]
    if (lastSegment) {
      return decodeURIComponent(lastSegment).toUpperCase()
    }
  } catch {
    // Raw credential code directly scanned
  }
  return trimmed.toUpperCase()
}

export function buildLinkedInAddToProfileUrl(params: {
  name: string
  organizationName: string
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  certUrl: string
  certId: string
}): string {
  const query = new URLSearchParams({
    startTask: 'CERTIFICATION_NAME',
    name: params.name,
    organizationName: params.organizationName,
    certUrl: params.certUrl,
    certId: params.certId,
  })

  if (params.issuedAtUtc) {
    const issued = new Date(params.issuedAtUtc)
    if (!Number.isNaN(issued.getTime())) {
      query.set('issueYear', String(issued.getUTCFullYear()))
      query.set('issueMonth', String(issued.getUTCMonth() + 1))
    }
  }

  if (params.expiresAtUtc) {
    const expires = new Date(params.expiresAtUtc)
    if (!Number.isNaN(expires.getTime())) {
      query.set('expirationYear', String(expires.getUTCFullYear()))
      query.set('expirationMonth', String(expires.getUTCMonth() + 1))
    }
  }

  return `https://www.linkedin.com/profile/add?${query.toString()}`
}
