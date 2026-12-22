import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { BadgeCheck, Building2, ExternalLink, Search, ShieldAlert } from 'lucide-react'
import { useI18n } from '@/i18n/I18nContext'
import { apiRequest } from '@/lib/api'
import { formatDate, humanizeKey } from '@/lib/utils'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import type { PublicDirectoryResponse, TrustTier } from '@/types/api'

function tierVariant(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

export function PublicDirectoryPage() {
  const { orgSlug = '' } = useParams<{ orgSlug: string }>()
  const { t, locale } = useI18n()
  const [searchInput, setSearchInput] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [page, setPage] = useState(1)

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
      setPage(1)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const query = new URLSearchParams({ page: String(page), pageSize: '18' })
  if (debouncedSearch) query.set('search', debouncedSearch)

  const { data, isLoading, isError } = useQuery({
    queryKey: ['public-directory', orgSlug, debouncedSearch, page],
    queryFn: () =>
      apiRequest<PublicDirectoryResponse>(
        `/api/public/directory/${encodeURIComponent(orgSlug)}?${query.toString()}`,
        { authenticated: false },
      ),
    enabled: Boolean(orgSlug),
    retry: false,
  })

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main className="mx-auto max-w-6xl px-4 py-10 sm:px-6 sm:py-14">
        {isLoading && (
          <div className="space-y-4">
            <Skeleton className="h-24 w-full" />
            <Skeleton className="h-10 w-full" />
            <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
              <Skeleton className="h-44 w-full" />
              <Skeleton className="h-44 w-full" />
              <Skeleton className="h-44 w-full" />
            </div>
          </div>
        )}

        {isError && (
          <div className="flex flex-col items-center justify-center gap-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)] py-16 text-center">
            <ShieldAlert className="h-7 w-7 text-[var(--text-muted)]" />
            <p className="max-w-md text-sm text-[var(--text-secondary)]">{t('directory.notEnabled')}</p>
            <Button asChild size="sm" variant="outline">
              <Link to="/">{t('verify.backHome')}</Link>
            </Button>
          </div>
        )}

        {data && (
          <div className="space-y-6">
            {/* Organization Trust Header */}
            <header className="flex flex-wrap items-start justify-between gap-4 border-b border-[var(--border-hairline)] pb-6">
              <div className="space-y-1.5">
                <div className="flex flex-wrap items-center gap-2">
                  <Building2 className="h-5 w-5 text-[var(--text-secondary)]" />
                  <h1 className="text-xl font-semibold tracking-tight">{data.organization.name}</h1>
                  <Badge variant={tierVariant(data.organization.trustTier)}>
                    <BadgeCheck className="h-3.5 w-3.5" />
                    <span>{t(`verify.trustTier.${data.organization.trustTier}`)}</span>
                  </Badge>
                </div>
                <p className="text-sm text-[var(--text-secondary)]">
                  {t('directory.subtitle')}
                  {data.organization.websiteDomain ? (
                    <span className="ml-2 font-mono text-xs text-emerald-700 dark:text-emerald-400">
                      {data.organization.websiteDomain}
                    </span>
                  ) : null}
                </p>
              </div>
              <Badge variant="neutral" className="tabular-nums">
                {t('directory.activeCount', { count: data.entries.totalCount })}
              </Badge>
            </header>

            {/* Search Input */}
            <div className="relative max-w-lg">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
              <Input
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                placeholder={t('directory.searchPlaceholder')}
                className="pl-9"
              />
            </div>

            {data.entries.items.length === 0 ? (
              <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-14 text-center text-sm text-[var(--text-muted)]">
                {t('directory.empty')}
              </div>
            ) : (
              <>
                <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
                  {data.entries.items.map((entry) => {
                    const metaEntries = Object.entries(entry.metadata || {}).slice(0, 4)
                    return (
                      <article
                        key={entry.documentCode}
                        className="flex flex-col justify-between space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5"
                      >
                        <div className="space-y-2.5">
                          <div className="flex items-center justify-between gap-2">
                            <Badge variant="emerald">{t('verify.status.Valid')}</Badge>
                            <span className="font-mono text-[11px] text-[var(--text-muted)]">{entry.documentCode}</span>
                          </div>
                          <div>
                            <h2 className="text-sm font-semibold text-[var(--text-primary)]">{entry.recipientName}</h2>
                            <p className="mt-0.5 text-xs text-[var(--text-secondary)]">{entry.title}</p>
                          </div>

                          {metaEntries.length > 0 && (
                            <dl className="grid grid-cols-2 gap-1.5 pt-1 text-[11px]">
                              {metaEntries.map(([k, v]) => (
                                <div
                                  key={k}
                                  className="rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-2 py-1"
                                >
                                  <dt className="text-[var(--text-muted)]">{humanizeKey(k)}</dt>
                                  <dd className="truncate font-medium">
                                    {typeof v === 'object' ? JSON.stringify(v) : String(v)}
                                  </dd>
                                </div>
                              ))}
                            </dl>
                          )}
                        </div>

                        <div className="flex items-center justify-between border-t border-[var(--border-hairline)] pt-3 text-xs text-[var(--text-muted)] tabular-nums">
                          <span>
                            {entry.expiresAtUtc ? formatDate(entry.expiresAtUtc, locale) : t('common.noExpiration')}
                          </span>
                          <Button asChild size="sm" variant="outline">
                            <Link to={`/verify/${encodeURIComponent(entry.documentCode)}`}>
                              <span>{t('directory.verifyLive')}</span>
                              <ExternalLink className="h-3 w-3" />
                            </Link>
                          </Button>
                        </div>
                      </article>
                    )
                  })}
                </div>

                {data.entries.totalPages > 1 && (
                  <div className="flex items-center justify-end gap-2">
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={page <= 1}
                      onClick={() => setPage((p) => Math.max(1, p - 1))}
                    >
                      {t('documents.prev')}
                    </Button>
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={page >= data.entries.totalPages}
                      onClick={() => setPage((p) => p + 1)}
                    >
                      {t('documents.next')}
                    </Button>
                  </div>
                )}
              </>
            )}
          </div>
        )}
      </main>
    </div>
  )
}
