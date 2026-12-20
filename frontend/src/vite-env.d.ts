/// <reference types="vite/client" />

interface ImportMetaEnv {
  readonly VITE_API_BASE_URL?: string
  readonly VITE_BRAND_NAME?: string
  readonly VITE_CODE_PREFIX?: string
  readonly VITE_DNS_TXT_PREFIX?: string
  readonly VITE_STUDIO_NAME?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
