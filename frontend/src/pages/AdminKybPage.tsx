import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AlertTriangle,
  CheckCircle2,
  FileText,
  Loader2,
  ShieldAlert,
  XCircle,
} from 'lucide-react'
import { toast } from 'sonner'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiDownloadBlob, apiRequest, openBlobInNewTab } from '@/lib/api'
import { formatDateTime } from '@/lib/utils'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { Textarea } from '@/components/ui/textarea'
import type { KybRequestDto, KybStatus } from '@/types/api'

function kybBadge(status: KybStatus): 'emerald' | 'amber' | 'rose' {
  if (status === 'Approved') return 'emerald'
  if (status === 'Rejected') return 'rose'
  return 'amber'
}

export function AdminKybPage() {
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()
  const [statusFilter, setStatusFilter] = useState<string>('PendingReview')
  const [decisionTarget, setDecisionTarget] = useState<{ item: KybRequestDto; mode: 'approve' | 'reject' } | null>(null)
  const [reviewNote, setReviewNote] = useState('')
  const [openingFileKey, setOpeningFileKey] = useState<string | null>(null)

  const queryPath = statusFilter
    ? `/api/admin/kyb/requests?status=${statusFilter}&page=1&pageSize=30`
    : '/api/admin/kyb/requests?page=1&pageSize=30'

  const { data: requests, isLoading, isError, refetch } = useQuery({
    queryKey: ['admin-kyb', statusFilter],
    queryFn: () => apiRequest<KybRequestDto[]>(queryPath),
  })

  const decisionMutation = useMutation({
    mutationFn: (payload: { id: string; mode: 'approve' | 'reject'; note: string }) =>
      apiRequest<KybRequestDto>(`/api/admin/kyb/requests/${payload.id}/${payload.mode}`, {
        method: 'POST',
        body: { reviewNote: payload.note.trim() || null },
      }),
    onSuccess: (_data, vars) => {
      toast.success(vars.mode === 'approve' ? t('adminKyb.approved') : t('adminKyb.rejected'))
      setDecisionTarget(null)
      setReviewNote('')
      void queryClient.invalidateQueries({ queryKey: ['admin-kyb'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('adminKyb.errorLoad'))
    },
  })

  const handleOpenPrivateFile = async (requestId: string, fileType: 'tax-certificate' | 'authorization-letter') => {
    const key = `${requestId}-${fileType}`
    setOpeningFileKey(key)
    try {
      const { blob } = await apiDownloadBlob(`/api/admin/kyb/requests/${requestId}/files/${fileType}`, {
        fallbackFileName: `${fileType}.pdf`,
      })
      openBlobInNewTab(blob)
    } catch (err) {
      toast.error(err instanceof ApiError ? err.message : t('adminKyb.errorLoad'))
    } finally {
      setOpeningFileKey(null)
    }
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">{t('adminKyb.title')}</h1>
        <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('adminKyb.subtitle')}</p>
      </div>

      {/* Filter Strip */}
      <div className="flex flex-wrap items-center gap-1.5 border-b border-[var(--border-hairline)] pb-4">
        {[
          { value: 'PendingReview', label: t('trust.kyb.statuses.PendingReview') },
          { value: 'Approved', label: t('trust.kyb.statuses.Approved') },
          { value: 'Rejected', label: t('trust.kyb.statuses.Rejected') },
          { value: '', label: t('adminKyb.filterAll') },
        ].map((f) => (
          <Button
            key={f.value}
            size="sm"
            variant={statusFilter === f.value ? 'default' : 'outline'}
            onClick={() => setStatusFilter(f.value)}
          >
            {f.label}
          </Button>
        ))}
      </div>

      {isLoading && (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Skeleton key={i} className="h-32 w-full" />
          ))}
        </div>
      )}

      {isError && (
        <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
          <span className="flex items-center gap-2">
            <AlertTriangle className="h-4 w-4" />
            {t('adminKyb.errorLoad')}
          </span>
          <Button variant="outline" size="sm" onClick={() => void refetch()}>
            {t('common.retry')}
          </Button>
        </div>
      )}

      {requests && requests.length === 0 && (
        <div className="flex flex-col items-center justify-center gap-2 rounded-lg border border-dashed border-[var(--border-hairline)] py-14 text-center text-sm text-[var(--text-muted)]">
          <ShieldAlert className="h-6 w-6" />
          <p>{t('adminKyb.empty')}</p>
        </div>
      )}

      {requests && requests.length > 0 && (
        <div className="space-y-4">
          {requests.map((req) => (
            <article
              key={req.id}
              className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5"
            >
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <div className="flex flex-wrap items-center gap-2">
                    <h2 className="text-sm font-semibold text-[var(--text-primary)]">{req.organizationName}</h2>
                    <span className="font-mono text-xs text-[var(--text-muted)]">{req.organizationSlug}</span>
                    <Badge variant={kybBadge(req.status)}>{t(`trust.kyb.statuses.${req.status}`)}</Badge>
                  </div>
                  <p className="mt-1 text-xs text-[var(--text-secondary)]">
                    {req.legalEntityName}
                    {req.websiteDomain ? ` · ${req.websiteDomain}` : ''}
                  </p>
                </div>
                <span className="text-xs text-[var(--text-muted)] tabular-nums">
                  {t('adminKyb.submittedAt')}: {formatDateTime(req.createdAtUtc, locale)}
                </span>
              </div>

              <dl className="grid gap-3 border-y border-[var(--border-hairline)] py-3 text-xs sm:grid-cols-3">
                <div>
                  <dt className="text-[var(--text-muted)]">{t('adminKyb.taxNumber')}</dt>
                  <dd className="mt-0.5 font-mono font-medium">{req.taxNumber}</dd>
                </div>
                <div>
                  <dt className="text-[var(--text-muted)]">{t('adminKyb.taxOffice')}</dt>
                  <dd className="mt-0.5 font-medium">{req.taxOffice}</dd>
                </div>
                <div>
                  <dt className="text-[var(--text-muted)]">{t('adminKyb.mersis')}</dt>
                  <dd className="mt-0.5 font-mono font-medium">{req.mersisNumber || '—'}</dd>
                </div>
              </dl>

              {req.reviewNote && (
                <p className="rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-3 py-2 text-xs text-[var(--text-secondary)]">
                  {req.reviewNote}
                </p>
              )}

              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap gap-2">
                  {req.hasTaxCertificate && (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      disabled={openingFileKey === `${req.id}-tax-certificate`}
                      onClick={() => void handleOpenPrivateFile(req.id, 'tax-certificate')}
                    >
                      {openingFileKey === `${req.id}-tax-certificate` ? (
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                      ) : (
                        <FileText className="h-3.5 w-3.5" />
                      )}
                      <span>{t('adminKyb.viewTaxCert')}</span>
                    </Button>
                  )}
                  {req.hasAuthorizationLetter && (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      disabled={openingFileKey === `${req.id}-authorization-letter`}
                      onClick={() => void handleOpenPrivateFile(req.id, 'authorization-letter')}
                    >
                      {openingFileKey === `${req.id}-authorization-letter` ? (
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                      ) : (
                        <FileText className="h-3.5 w-3.5" />
                      )}
                      <span>{t('adminKyb.viewAuthLetter')}</span>
                    </Button>
                  )}
                </div>

                {req.status === 'PendingReview' && (
                  <div className="flex items-center gap-2">
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      onClick={() => {
                        setDecisionTarget({ item: req, mode: 'reject' })
                        setReviewNote('')
                      }}
                    >
                      <XCircle className="h-3.5 w-3.5 text-rose-600" />
                      <span>{t('adminKyb.reject')}</span>
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      onClick={() => {
                        setDecisionTarget({ item: req, mode: 'approve' })
                        setReviewNote('')
                      }}
                    >
                      <CheckCircle2 className="h-3.5 w-3.5" />
                      <span>{t('adminKyb.approve')}</span>
                    </Button>
                  </div>
                )}
              </div>
            </article>
          ))}
        </div>
      )}

      {/* Approve / Reject Decision Dialog */}
      <Dialog open={Boolean(decisionTarget)} onOpenChange={(o) => !o && setDecisionTarget(null)}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>
              {decisionTarget?.mode === 'approve' ? t('adminKyb.approveTitle') : t('adminKyb.rejectTitle')}
            </DialogTitle>
            <DialogDescription>
              {decisionTarget?.mode === 'approve' ? t('adminKyb.approveDesc') : t('adminKyb.rejectDesc')}
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="kyb-review-note">{t('adminKyb.reviewNote')}</Label>
              <Textarea
                id="kyb-review-note"
                value={reviewNote}
                onChange={(e) => setReviewNote(e.target.value)}
                placeholder={t('adminKyb.reviewNotePlaceholder')}
              />
            </div>

            <div className="flex justify-end gap-2">
              <Button type="button" variant="outline" onClick={() => setDecisionTarget(null)}>
                {t('common.cancel')}
              </Button>
              <Button
                type="button"
                variant={decisionTarget?.mode === 'reject' ? 'destructive' : 'default'}
                disabled={
                  decisionMutation.isPending ||
                  (decisionTarget?.mode === 'reject' && reviewNote.trim().length < 3)
                }
                onClick={() => {
                  if (!decisionTarget) return
                  decisionMutation.mutate({
                    id: decisionTarget.item.id,
                    mode: decisionTarget.mode,
                    note: reviewNote,
                  })
                }}
              >
                {decisionMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>
                  {decisionTarget?.mode === 'approve' ? t('adminKyb.approve') : t('adminKyb.reject')}
                </span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>
    </div>
  )
}
