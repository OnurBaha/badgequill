import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { AlertTriangle, Clock, ExternalLink, RefreshCw, ShieldAlert } from 'lucide-react'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'
import { apiRequest } from '@/lib/api'
import { formatDate, formatDateTime } from '@/lib/utils'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import type { AnalyticsOverviewDto } from '@/types/api'

export function DashboardPage() {
  const { user } = useAuth()
  const { t, locale } = useI18n()
  const isOrgMember = Boolean(user?.organizationId)

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['analytics', 'overview'],
    queryFn: () => apiRequest<AnalyticsOverviewDto>('/api/analytics/overview?trendDays=30'),
    enabled: isOrgMember,
  })

  if (!isOrgMember) {
    return (
      <div className="space-y-6">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{t('dashboard.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('dashboard.subtitle')}</p>
        </div>

        <div className="flex items-start gap-3 rounded-lg border border-blue-200 bg-blue-50/70 p-4 text-sm text-blue-900 dark:border-blue-900/60 dark:bg-blue-950/40 dark:text-blue-200">
          <ShieldAlert className="mt-0.5 h-5 w-5 shrink-0" />
          <div className="space-y-2">
            <p>{t('dashboard.platformAdminBanner')}</p>
            <Button asChild size="sm" variant="secondary">
              <Link to="/admin/kyb">{t('common.adminKyb')}</Link>
            </Button>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className="space-y-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{t('dashboard.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('dashboard.subtitle')}</p>
        </div>
        <Button variant="outline" size="sm" onClick={() => void refetch()}>
          <RefreshCw className="h-3.5 w-3.5" />
          <span>{t('common.retry')}</span>
        </Button>
      </div>

      {isLoading && (
        <div className="space-y-6">
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-6">
            {Array.from({ length: 6 }).map((_, idx) => (
              <Skeleton key={idx} className="h-20 w-full" />
            ))}
          </div>
          <Skeleton className="h-56 w-full" />
        </div>
      )}

      {isError && (
        <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
          <span className="flex items-center gap-2">
            <AlertTriangle className="h-4 w-4" />
            {t('dashboard.errorLoad')}
          </span>
          <Button variant="outline" size="sm" onClick={() => void refetch()}>
            {t('common.retry')}
          </Button>
        </div>
      )}

      {data && (
        <>
          {/* Flat Horizontal KPI Strip */}
          <div className="grid grid-cols-2 divide-y border-y border-[var(--border-hairline)] sm:grid-cols-3 sm:divide-y-0 lg:grid-cols-6 lg:divide-x">
            {[
              { label: t('dashboard.kpiTotal'), value: data.kpis.totalDocuments, tone: 'text-[var(--text-primary)]' },
              { label: t('dashboard.kpiValid'), value: data.kpis.activeValidDocuments, tone: 'text-emerald-600 dark:text-emerald-400' },
              { label: t('dashboard.kpiPending'), value: data.kpis.pendingApprovalDocuments, tone: 'text-amber-600 dark:text-amber-400' },
              { label: t('dashboard.kpiExpiring'), value: data.kpis.expiringWithin30Days, tone: 'text-amber-600 dark:text-amber-400' },
              { label: t('dashboard.kpiRevoked'), value: data.kpis.revokedDocuments, tone: 'text-rose-600 dark:text-rose-400' },
              { label: t('dashboard.kpiHumanScans'), value: data.kpis.humanScansLast30Days, tone: 'text-blue-600 dark:text-blue-400' },
            ].map((item) => (
              <div key={item.label} className="px-4 py-4">
                <p className="text-xs text-[var(--text-muted)]">{item.label}</p>
                <p className={`mt-1 text-2xl font-semibold tabular-nums ${item.tone}`}>{item.value}</p>
              </div>
            ))}
          </div>

          <div className="grid gap-8 lg:grid-cols-2">
            {/* Expiring Soon */}
            <section className="space-y-3">
              <div className="flex items-center justify-between border-b border-[var(--border-hairline)] pb-2.5">
                <h2 className="flex items-center gap-2 text-sm font-semibold">
                  <Clock className="h-4 w-4 text-amber-500" />
                  <span>{t('dashboard.expiringTitle')}</span>
                </h2>
                <Badge variant="amber" className="tabular-nums">
                  {data.expiringSoonDocuments.length}
                </Badge>
              </div>

              {data.expiringSoonDocuments.length === 0 ? (
                <p className="py-6 text-sm text-[var(--text-muted)]">{t('dashboard.expiringEmpty')}</p>
              ) : (
                <div className="divide-y divide-[var(--border-hairline)]">
                  {data.expiringSoonDocuments.map((doc) => (
                    <div key={doc.documentId} className="flex items-center justify-between gap-3 py-3">
                      <div className="min-w-0">
                        <p className="truncate text-sm font-medium">{doc.title}</p>
                        <p className="truncate text-xs text-[var(--text-secondary)]">
                          {doc.recipientName} · <span className="font-mono">{doc.documentCode}</span>
                        </p>
                      </div>
                      <div className="flex shrink-0 items-center gap-2">
                        <Badge variant="amber" className="tabular-nums">
                          {t('dashboard.daysLeft', { days: doc.daysRemaining })}
                        </Badge>
                        <Link
                          to={`/verify/${doc.documentCode}`}
                          className="text-[var(--text-muted)] hover:text-[var(--text-primary)]"
                          aria-label={doc.documentCode}
                        >
                          <ExternalLink className="h-3.5 w-3.5" />
                        </Link>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </section>

            {/* Top Verified */}
            <section className="space-y-3">
              <div className="flex items-center justify-between border-b border-[var(--border-hairline)] pb-2.5">
                <h2 className="text-sm font-semibold">{t('dashboard.topVerifiedTitle')}</h2>
              </div>

              {data.topVerifiedDocuments.length === 0 ? (
                <p className="py-6 text-sm text-[var(--text-muted)]">{t('dashboard.topVerifiedEmpty')}</p>
              ) : (
                <div className="divide-y divide-[var(--border-hairline)]">
                  {data.topVerifiedDocuments.map((doc) => (
                    <div key={doc.documentId} className="flex items-center justify-between gap-3 py-3">
                      <div className="min-w-0">
                        <Link
                          to={`/verify/${doc.documentCode}`}
                          className="truncate text-sm font-medium hover:underline"
                        >
                          {doc.title}
                        </Link>
                        <p className="truncate text-xs text-[var(--text-secondary)]">
                          {doc.recipientName} · <span className="font-mono">{doc.documentCode}</span>
                        </p>
                      </div>
                      <Badge variant="neutral" className="tabular-nums">
                        {t('dashboard.scansCount', { count: doc.humanScanCount })}
                      </Badge>
                    </div>
                  ))}
                </div>
              )}
            </section>
          </div>

          {/* Audit Feed */}
          <section className="space-y-3">
            <div className="border-b border-[var(--border-hairline)] pb-2.5">
              <h2 className="text-sm font-semibold">{t('dashboard.auditTitle')}</h2>
            </div>

            {data.recentAuditFeed.length === 0 ? (
              <p className="py-6 text-sm text-[var(--text-muted)]">{t('dashboard.auditEmpty')}</p>
            ) : (
              <div className="divide-y divide-[var(--border-hairline)]">
                {data.recentAuditFeed.map((item) => (
                  <div key={item.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5 text-sm">
                    <div className="flex items-center gap-2.5">
                      <span className="font-mono text-xs font-medium text-[var(--text-primary)]">{item.action}</span>
                      <span className="text-xs text-[var(--text-muted)]">{item.entityType}</span>
                    </div>
                    <span className="text-xs text-[var(--text-muted)] tabular-nums">
                      {formatDateTime(item.createdAtUtc, locale)}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </section>

          <p className="text-xs text-[var(--text-muted)] tabular-nums">
            {formatDate(new Date().toISOString(), locale)}
          </p>
        </>
      )}
    </div>
  )
}
