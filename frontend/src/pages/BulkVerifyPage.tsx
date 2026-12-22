import { useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation } from '@tanstack/react-query'
import {
  Download,
  ExternalLink,
  FileSpreadsheet,
  Loader2,
  ShieldCheck,
  Upload,
} from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiRequest, triggerBlobDownload } from '@/lib/api'
import { formatDate } from '@/lib/utils'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { Textarea } from '@/components/ui/textarea'
import type { BulkVerificationResponse, VerificationStatus } from '@/types/api'

function statusVariant(status: VerificationStatus): 'emerald' | 'amber' | 'rose' | 'crimson' | 'neutral' {
  switch (status) {
    case 'Valid':
      return 'emerald'
    case 'Expired':
      return 'amber'
    case 'Revoked':
      return 'rose'
    case 'Tampered':
      return 'crimson'
    default:
      return 'neutral'
  }
}

function parseCodes(raw: string): string[] {
  const tokens = raw
    .split(/[\r\n,;\t]+/)
    .map((s) => s.replace(/^"+|"+$/g, '').trim().toUpperCase())
    .filter((s) => s.length >= 4 && s !== 'DOCUMENTCODE' && s !== 'CODE')
  return Array.from(new Set(tokens))
}

export function BulkVerifyPage() {
  const { t, locale } = useI18n()
  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const [rawInput, setRawInput] = useState('')
  const [result, setResult] = useState<BulkVerificationResponse | null>(null)
  const [statusFilter, setStatusFilter] = useState<string>('')

  const parsedCodes = useMemo(() => parseCodes(rawInput), [rawInput])

  const verifyMutation = useMutation({
    mutationFn: (codes: string[]) =>
      apiRequest<BulkVerificationResponse>('/api/public/verify/bulk', {
        method: 'POST',
        body: { codes },
        authenticated: false,
      }),
    onSuccess: (res) => {
      setResult(res)
      setStatusFilter('')
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const handleCsvUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    if (!file) return
    const text = await file.text()
    setRawInput(text)
    e.target.value = ''
  }

  const handleRun = () => {
    if (parsedCodes.length === 0) {
      toast.error(t('bulkVerify.emptyInput'))
      return
    }
    if (parsedCodes.length > 500) {
      toast.error(t('bulkVerify.maxLimit'))
      return
    }
    verifyMutation.mutate(parsedCodes)
  }

  const handleExportCsv = () => {
    if (!result) return
    const headers = ['DocumentCode', 'Status', 'IntegrityValid', 'RecipientName', 'Title', 'Issuer', 'IssuedAtUtc', 'ExpiresAtUtc']
    const rows = result.results.map((r) => [
      r.documentCode,
      r.verificationStatus,
      String(r.isIntegrityValid),
      r.recipientName ?? '',
      r.title ?? '',
      r.issuerName ?? '',
      r.issuedAtUtc ?? '',
      r.expiresAtUtc ?? '',
    ])
    const csv = [headers, ...rows]
      .map((cols) => cols.map((c) => `"${c.replace(/"/g, '""')}"`).join(','))
      .join('\n')
    triggerBlobDownload(
      new Blob([csv], { type: 'text/csv;charset=utf-8' }),
      `${brandConfig.codePrefix.toLowerCase()}-bulk-verification-results.csv`,
    )
  }

  const visibleRows = result
    ? statusFilter
      ? result.results.filter((r) => r.verificationStatus === statusFilter)
      : result.results
    : []

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main className="mx-auto max-w-6xl px-4 py-10 sm:px-6 sm:py-14">
        <div className="space-y-6">
          <div className="space-y-1.5">
            <h1 className="text-2xl font-semibold tracking-tight">{t('bulkVerify.title')}</h1>
            <p className="text-sm text-[var(--text-secondary)]">{t('bulkVerify.subtitle')}</p>
          </div>

          <section className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <Label htmlFor="bulk-codes-input">{t('bulkVerify.inputLabel')}</Label>
              <div>
                <input
                  ref={fileInputRef}
                  type="file"
                  accept=".csv,.txt,text/csv,text/plain"
                  className="hidden"
                  onChange={(e) => void handleCsvUpload(e)}
                />
                <Button type="button" variant="outline" size="sm" onClick={() => fileInputRef.current?.click()}>
                  <Upload className="h-3.5 w-3.5" />
                  <span>{t('bulkVerify.uploadCsv')}</span>
                </Button>
              </div>
            </div>

            <Textarea
              id="bulk-codes-input"
              rows={5}
              value={rawInput}
              onChange={(e) => setRawInput(e.target.value)}
              placeholder={`${brandConfig.sampleValidCode}\n${brandConfig.codePrefix}-2025-H4R8T2V5\n${brandConfig.codePrefix}-2026-R3V9X1C4`}
              className="font-mono text-xs uppercase"
            />

            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-xs text-[var(--text-muted)] tabular-nums">
                {parsedCodes.length} / 500
              </span>
              <Button
                type="button"
                disabled={parsedCodes.length === 0 || verifyMutation.isPending}
                onClick={handleRun}
              >
                {verifyMutation.isPending ? (
                  <Loader2 className="h-4 w-4 animate-spin" />
                ) : (
                  <ShieldCheck className="h-4 w-4" />
                )}
                <span>{t('bulkVerify.runCheck', { count: parsedCodes.length })}</span>
              </Button>
            </div>
          </section>

          {result && (
            <div className="space-y-5">
              {/* Summary KPI Strip */}
              <div className="grid grid-cols-2 divide-y border-y border-[var(--border-hairline)] sm:grid-cols-3 lg:grid-cols-6 lg:divide-x lg:divide-y-0">
                {[
                  { label: t('bulkVerify.allResults'), val: result.totalRequested, tone: 'text-[var(--text-primary)]' },
                  { label: t('verify.status.Valid'), val: result.validCount, tone: 'text-emerald-600 dark:text-emerald-400' },
                  { label: t('verify.status.Expired'), val: result.expiredCount, tone: 'text-amber-600 dark:text-amber-400' },
                  { label: t('verify.status.Revoked'), val: result.revokedCount, tone: 'text-rose-600 dark:text-rose-400' },
                  { label: t('verify.status.Tampered'), val: result.tamperedCount, tone: 'text-red-700 dark:text-red-400' },
                  { label: t('verify.status.NotFound'), val: result.notFoundCount, tone: 'text-[var(--text-muted)]' },
                ].map((k) => (
                  <div key={k.label} className="px-4 py-3">
                    <p className="text-xs text-[var(--text-muted)]">{k.label}</p>
                    <p className={`mt-1 text-xl font-semibold tabular-nums ${k.tone}`}>{k.val}</p>
                  </div>
                ))}
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap gap-1.5">
                  {(['', 'Valid', 'Expired', 'Revoked', 'Tampered', 'NotFound'] as const).map((st) => (
                    <Button
                      key={st || 'all'}
                      size="sm"
                      variant={statusFilter === st ? 'default' : 'outline'}
                      onClick={() => setStatusFilter(st)}
                    >
                      {st ? t(`verify.status.${st}`) : t('bulkVerify.allResults')}
                    </Button>
                  ))}
                </div>
                <Button variant="outline" size="sm" onClick={handleExportCsv}>
                  <Download className="h-3.5 w-3.5" />
                  <span>{t('bulkVerify.exportCsv')}</span>
                </Button>
              </div>

              <div className="overflow-x-auto rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
                <table className="w-full min-w-[720px] text-left text-sm">
                  <thead className="border-b border-[var(--border-hairline)] bg-[var(--bg-subtle)] text-xs text-[var(--text-muted)]">
                    <tr>
                      <th className="px-4 py-2.5">{t('documents.columns.code')}</th>
                      <th className="px-4 py-2.5">{t('documents.columns.status')}</th>
                      <th className="px-4 py-2.5">{t('documents.columns.document')}</th>
                      <th className="px-4 py-2.5">{t('verify.fields.issuer')}</th>
                      <th className="px-4 py-2.5">{t('documents.columns.dates')}</th>
                      <th className="px-4 py-2.5 text-right">{t('documents.columns.actions')}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-[var(--border-hairline)]">
                    {visibleRows.map((row) => (
                      <tr key={row.documentCode} className="hover:bg-[var(--bg-subtle)]/50">
                        <td className="px-4 py-2.5 font-mono text-xs font-medium">{row.documentCode}</td>
                        <td className="px-4 py-2.5">
                          <Badge variant={statusVariant(row.verificationStatus)}>
                            {t(`verify.status.${row.verificationStatus}`)}
                          </Badge>
                        </td>
                        <td className="px-4 py-2.5">
                          <p className="text-xs font-medium">{row.title || '—'}</p>
                          <p className="text-[11px] text-[var(--text-secondary)]">{row.recipientName || '—'}</p>
                        </td>
                        <td className="px-4 py-2.5 text-xs text-[var(--text-secondary)]">{row.issuerName || '—'}</td>
                        <td className="px-4 py-2.5 text-xs text-[var(--text-muted)] tabular-nums">
                          {row.issuedAtUtc ? formatDate(row.issuedAtUtc, locale) : '—'}
                        </td>
                        <td className="px-4 py-2.5 text-right">
                          {row.verifyUrl ? (
                            <Button asChild size="sm" variant="ghost">
                              <Link to={`/verify/${encodeURIComponent(row.documentCode)}`}>
                                <ExternalLink className="h-3.5 w-3.5" />
                              </Link>
                            </Button>
                          ) : (
                            <FileSpreadsheet className="ml-auto h-3.5 w-3.5 text-[var(--text-muted)] opacity-30" />
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      </main>
    </div>
  )
}
