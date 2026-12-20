import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import tr from './tr.json'
import en from './en.json'

export type Locale = 'tr' | 'en'

type Dictionary = typeof tr

const dictionaries: Record<Locale, Dictionary> = { tr, en }
const STORAGE_KEY = 'bq_locale'

interface I18nContextValue {
  locale: Locale
  setLocale: (locale: Locale) => void
  toggleLocale: () => void
  t: (key: string, params?: Record<string, string | number>) => string
}

const I18nContext = createContext<I18nContextValue | null>(null)

function getInitialLocale(): Locale {
  const saved = localStorage.getItem(STORAGE_KEY)
  if (saved === 'tr' || saved === 'en') {
    return saved
  }
  return navigator.language.toLowerCase().startsWith('tr') ? 'tr' : 'en'
}

function lookupPath(dict: Record<string, unknown>, path: string): string | undefined {
  const segments = path.split('.')
  let current: unknown = dict
  for (const segment of segments) {
    if (current && typeof current === 'object' && segment in current) {
      current = (current as Record<string, unknown>)[segment]
    } else {
      return undefined
    }
  }
  return typeof current === 'string' ? current : undefined
}

export function I18nProvider({ children }: { children: ReactNode }) {
  const [locale, setLocaleState] = useState<Locale>(getInitialLocale)

  useEffect(() => {
    document.documentElement.lang = locale
    localStorage.setItem(STORAGE_KEY, locale)
  }, [locale])

  const t = useCallback(
    (key: string, params?: Record<string, string | number>): string => {
      const raw =
        lookupPath(dictionaries[locale] as unknown as Record<string, unknown>, key) ??
        lookupPath(dictionaries.en as unknown as Record<string, unknown>, key) ??
        key

      if (!params) return raw
      return Object.entries(params).reduce(
        (acc, [paramKey, paramValue]) => acc.replaceAll(`{{${paramKey}}}`, String(paramValue)),
        raw,
      )
    },
    [locale],
  )

  const value = useMemo<I18nContextValue>(
    () => ({
      locale,
      setLocale: setLocaleState,
      toggleLocale: () => setLocaleState((prev) => (prev === 'tr' ? 'en' : 'tr')),
      t,
    }),
    [locale, t],
  )

  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>
}

export function useI18n(): I18nContextValue {
  const ctx = useContext(I18nContext)
  if (!ctx) {
    throw new Error('useI18n must be used within I18nProvider')
  }
  return ctx
}
