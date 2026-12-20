import { useI18n } from '@/i18n/I18nContext'

export function WorkspacePlaceholderPage({ titleKey }: { titleKey: string }) {
  const { t } = useI18n()

  return (
    <div className="space-y-2">
      <h1 className="text-xl font-semibold tracking-tight text-[var(--text-primary)]">{t(titleKey)}</h1>
      <p className="max-w-xl text-sm text-[var(--text-secondary)]">{t('common.comingNextModule')}</p>
    </div>
  )
}
