import { Link, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { BadgeCheck, ExternalLink, FileText, ShieldAlert, ShieldCheck } from 'lucide-react'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { apiRequest } from '@/lib/api'
import { formatDate } from '@/lib/utils'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import type { PublicWalletPortfolioResponse, TrustTier } from '@/types/api'

function tierVariant(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

export function PublicPortfolioPage() {
  const { slug = '' } = useParams<{ slug: string }>()
  const { t, locale } = useI18n()

  const { data, isLoading, isError } = useQuery({
    queryKey: ['public-portfolio', slug],
    queryFn: () =>
      apiRequest<PublicWalletPortfolioResponse>(`/api/public/u/${encodeURIComponent(slug)}`, {
        authenticated: false,
      }),
    enabled: Boolean(slug),
    retry: false,
  })

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main className="mx-auto max-w-5xl px-4 py-10 sm:px-6 sm:py-14">
        {isLoading && (
          <div className="space-y-4">
            <Skeleton className="h-24 w-full" />
            <div className="grid gap-4 md:grid-cols-2">
              <Skeleton className="h-44 w-full" />
              <Skeleton className="h-44 w-full" />
            </div>
          </div>
        )}

        {isError && (
          <div className="flex flex-col items-center justify-center gap-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)] py-16 text-center">
            <ShieldAlert className="h-7 w-7 text-[var(--text-muted)]" />
            <p className="max-w-md text-sm text-[var(--text-secondary)]">{t('wallet.portfolioNotFound')}</p>
            <Button asChild size="sm" variant="outline">
              <Link to="/">{t('verify.backHome')}</Link>
            </Button>
          </div>
        )}

        {data && (
          <div className="space-y-8">
            <header className="space-y-3 border-b border-[var(--border-hairline)] pb-6">
              <div className="inline-flex items-center gap-1.5 rounded-full border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-2.5 py-0.5 text-xs font-medium text-[var(--text-secondary)]">
                <ShieldCheck className="h-3.5 w-3.5 text-emerald-600 dark:text-emerald-400" />
                <span>{t('wallet.portfolioBadge')}</span>
              </div>
              <div className="flex flex-wrap items-end justify-between gap-3">
                <div>
                  <h1 className="text-2xl font-semibold tracking-tight">{data.displayName}</h1>
                  {data.headline && <p className="mt-1 text-sm text-[var(--text-secondary)]">{data.headline}</p>}
                </div>
                <Badge variant="neutral" className="tabular-nums">
                  {t('wallet.verifiedCount', { count: data.credentialCount })}
                </Badge>
              </div>
            </header>

            {data.credentials.length === 0 ? (
              <p className="py-12 text-center text-sm text-[var(--text-muted)]">{t('wallet.emptyCredentials')}</p>
            ) : (
              <div className="grid gap-4 md:grid-cols-2">
                {data.credentials.map((cred) => {
                  const pdfUrl = `${brandConfig.apiBaseUrl}/api/public/verify/${encodeURIComponent(cred.documentCode)}/pdf`
                  return (
                    <article
                      key={cred.documentId}
                      className="flex flex-col justify-between space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5"
                    >
                      <div className="space-y-2.5">
                        <div className="flex items-center justify-between gap-2">
                          <Badge variant="neutral">
                            {t(`verify.categories.${cred.category}`) || cred.category}
                          </Badge>
                          {cred.isExpired && <Badge variant="amber">{t('verify.status.Expired')}</Badge>}
                        </div>
                        <h2 className="text-sm font-semibold">{cred.title}</h2>
                        <div className="flex flex-wrap items-center gap-1.5 text-xs text-[var(--text-secondary)]">
                          <span>{cred.organizationName}</span>
                          <Badge variant={tierVariant(cred.organizationTrustTier)} className="text-[10px]">
                            <BadgeCheck className="h-3 w-3" />
                            <span>{t(`verify.trustTier.${cred.organizationTrustTier}`)}</span>
                          </Badge>
                        </div>
                        <div className="flex items-center justify-between border-t border-[var(--border-hairline)] pt-2.5 text-xs text-[var(--text-muted)] tabular-nums">
                          <span className="font-mono">{cred.documentCode}</span>
                          <span>{formatDate(cred.issuedAtUtc, locale)}</span>
                        </div>
                      </div>

                      <div className="flex items-center gap-2">
                        <Button asChild size="sm" variant="secondary">
                          <Link to={`/verify/${encodeURIComponent(cred.documentCode)}`}>
                            <ExternalLink className="h-3.5 w-3.5" />
                            <span>{t('directory.verifyLive')}</span>
                          </Link>
                        </Button>
                        <Button asChild size="sm" variant="outline">
                          <a href={pdfUrl} target="_blank" rel="noopener noreferrer">
                            <FileText className="h-3.5 w-3.5" />
                            <span>PDF</span>
                          </a>
                        </Button>
                      </div>
                    </article>
                  )
                })}
              </div>
            )}
          </div>
        )}
      </main>
    </div>
  )
}
