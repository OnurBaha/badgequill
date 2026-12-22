export interface BrandConfig {
  brandName: string
  codePrefix: string
  dnsTxtPrefix: string
  studioName: string
  apiBaseUrl: string
  sampleValidCode: string
}

const trimTrailingSlash = (value: string): string => value.replace(/\/+$/, '')

const rawApiBaseUrl = import.meta.env.VITE_API_BASE_URL

export const brandConfig: BrandConfig = {
  brandName: import.meta.env.VITE_BRAND_NAME || 'BadgeQuill',
  codePrefix: import.meta.env.VITE_CODE_PREFIX || 'BQ',
  dnsTxtPrefix: import.meta.env.VITE_DNS_TXT_PREFIX || 'badgequill-verify',
  studioName: import.meta.env.VITE_STUDIO_NAME || 'KalibreWorks',
  apiBaseUrl: trimTrailingSlash(rawApiBaseUrl !== undefined ? rawApiBaseUrl : 'http://localhost:5205'),
  sampleValidCode: `${import.meta.env.VITE_CODE_PREFIX || 'BQ'}-2026-K9X4P2M7`,
}
