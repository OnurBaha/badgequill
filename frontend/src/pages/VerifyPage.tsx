import { useEffect, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import {
  AlertOctagon,
  AlertTriangle,
  ArrowLeft,
  BadgeCheck,
  CheckCircle2,
  ChevronDown,
  ChevronUp,
  Clock,
  Code2,
  Copy,
  Download,
  ExternalLink,
  FileJson,
  FileText,
  Flag,
  Image as ImageIcon,
  KeyRound,
  Link2,
  Loader2,
  RefreshCw,
  ShieldAlert,
  ShieldCheck,
  XCircle,
} from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { apiRequest } from '@/lib/api'
import { buildLinkedInAddToProfileUrl, formatDate, formatDateTime, humanizeKey } from '@/lib/utils'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import { Textarea } from '@/components/ui/textarea'
import type { FraudReportDto, PublicVerificationResponse, TrustTier, VerificationStatus } from '@/types/api'

function getStatusStyles(status: VerificationStatus) {
  switch (status) {
    case 'Valid':
      return {
        banner: 'border-emerald-200 bg-emerald-50/70 dark:border-emerald-900/60 dark:bg-emerald-950/30',
        iconColor: 'text-emerald-600 dark:text-emerald-400',
        badge: 'emerald' as const,
        Icon: CheckCircle2,
      }
    case 'Expired':
      return {
        banner: 'border-amber-200 bg-amber-50/70 dark:border-amber-900/60 dark:bg-amber-950/30',
        iconColor: 'text-amber-600 dark:text-amber-400',
        badge: 'amber' as const,
        Icon: Clock,
      }
    case 'Revoked':
      return {
        banner: 'border-rose-200 bg-rose-50/70 dark:border-rose-900/60 dark:bg-rose-950/30',
        iconColor: 'text-rose-600 dark:text-rose-400',
        badge: 'rose' as const,
        Icon: XCircle,
      }
    case 'Tampered':
      return {
        banner: 'border-red-300 bg-red-50 dark:border-red-900 dark:bg-red-950/50',
        iconColor: 'text-red-700 dark:text-red-400',
        badge: 'crimson' as const,
        Icon: AlertOctagon,
      }
    default:
      return {
        banner: 'border-[var(--border-hairline)] bg-[var(--bg-subtle)]',
        iconColor: 'text-[var(--text-muted)]',
        badge: 'neutral' as const,
        Icon: ShieldAlert,
      }
  }
}

function trustTierBadge(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

export function VerifyPage() {
  const { code = '' } = useParams<{ code: string }>()
  const [searchParams] = useSearchParams()
  const { t, locale } = useI18n()
  const [proofExpanded, setProofExpanded] = useState(false)
  const [embedOpen, setEmbedOpen] = useState(false)
  const [previewFailed, setPreviewFailed] = useState(false)
  const [fraudOpen, setFraudOpen] = useState(false)
  const [fraudReason, setFraudReason] = useState('SuspectedForgery')
  const [fraudDetails, setFraudDetails] = useState('')
  const [fraudEmail, setFraudEmail] = useState('')
  const [fraudBusy, setFraudBusy] = useState(false)

  const normalizedCode = code.trim().toUpperCase()
  const sourceParam = searchParams.get('source') === 'QrScan' ? 'QrScan' : 'DirectLink'

  useEffect(() => {
    setPreviewFailed(false)
    setProofExpanded(false)
  }, [normalizedCode])

  const resolveApiUrl = (urlOrPath: string) =>
    /^https?:\/\//i.test(urlOrPath)
      ? urlOrPath
      : `${brandConfig.apiBaseUrl}${urlOrPath.startsWith('/') ? urlOrPath : `/${urlOrPath}`}`

  const { data, isLoading, isError, refetch } = useQuery({
    queryKey: ['public-verify', normalizedCode, sourceParam],
    queryFn: () =>
      apiRequest<PublicVerificationResponse>(
        `/api/public/verify/${encodeURIComponent(normalizedCode)}?source=${sourceParam}`,
        { authenticated: false, allowNotFoundBody: true },
      ),
    enabled: Boolean(normalizedCode),
    retry: 1,
  })

  const copyToClipboard = async (text: string) => {
    try {
      await navigator.clipboard.writeText(text)
      toast.success(t('common.copied'))
    } catch {
      toast.error(t('verify.errorFetch'))
    }
  }

  const handleSubmitFraudReport = async (e: React.FormEvent) => {
    e.preventDefault()
    if (fraudDetails.trim().length < 10) return
    setFraudBusy(true)
    try {
      await apiRequest<FraudReportDto>('/api/public/fraud-reports', {
        method: 'POST',
        authenticated: false,
        body: {
          attemptedCode: normalizedCode,
          reasonCategory: fraudReason,
          details: fraudDetails.trim(),
          reporterEmail: fraudEmail.trim() || null,
        },
      })
      toast.success(t('fraud.submitted'))
      setFraudOpen(false)
      setFraudDetails('')
      setFraudEmail('')
    } catch {
      toast.error(t('verify.errorFetch'))
    } finally {
      setFraudBusy(false)
    }
  }

  const pdfUrl = `${brandConfig.apiBaseUrl}/api/public/verify/${encodeURIComponent(normalizedCode)}/pdf`
  const pngUrl = `${brandConfig.apiBaseUrl}/api/public/verify/${encodeURIComponent(normalizedCode)}/png`
  const badgeSvgUrl = `${brandConfig.apiBaseUrl}/api/public/badge/${encodeURIComponent(normalizedCode)}.svg`
  const badgeJsUrl = `${brandConfig.apiBaseUrl}/api/public/badge/${encodeURIComponent(normalizedCode)}.js`
  const currentVerifyUrl = window.location.href

  const scriptEmbedSnippet = `<script src="${badgeJsUrl}" async></script>`
  const imgEmbedSnippet = `<a href="${currentVerifyUrl}" target="_blank" rel="noopener noreferrer"><img src="${badgeSvgUrl}" alt="${brandConfig.brandName} Verification Badge" width="320" height="76" /></a>`

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main className="mx-auto max-w-5xl px-4 py-8 sm:px-6 sm:py-12">
        <div className="mb-6 flex flex-wrap items-center justify-between gap-3">
          <Link
            to="/"
            className="inline-flex items-center gap-1.5 text-xs font-medium text-[var(--text-secondary)] hover:text-[var(--text-primary)]"
          >
            <ArrowLeft className="h-3.5 w-3.5" />
            <span>{t('verify.backHome')}</span>
          </Link>
          <span className="font-mono text-xs text-[var(--text-muted)] tabular-nums">{normalizedCode}</span>
        </div>

        {/* Loading Skeleton */}
        {isLoading && (
          <div className="space-y-6">
            <Skeleton className="h-24 w-full" />
            <div className="grid gap-6 lg:grid-cols-5">
              <Skeleton className="h-80 lg:col-span-3" />
              <Skeleton className="h-80 lg:col-span-2" />
            </div>
          </div>
        )}

        {/* Network Error State */}
        {isError && (
          <div className="flex flex-col items-start justify-between gap-4 rounded-lg border border-rose-200 bg-rose-50/70 p-6 sm:flex-row sm:items-center dark:border-rose-900/60 dark:bg-rose-950/30">
            <div className="flex items-start gap-3">
              <AlertTriangle className="mt-0.5 h-5 w-5 shrink-0 text-rose-600 dark:text-rose-400" />
              <p className="text-sm text-rose-900 dark:text-rose-200">{t('verify.errorFetch')}</p>
            </div>
            <Button variant="outline" size="sm" onClick={() => void refetch()}>
              <RefreshCw className="h-3.5 w-3.5" />
              <span>{t('common.retry')}</span>
            </Button>
          </div>
        )}

        {/* Verification Result */}
        {data && (() => {
          const style = getStatusStyles(data.verificationStatus)
          const StatusIcon = style.Icon
          const doc = data.document
          const issuer = data.issuer
          const proof = data.cryptographicProof
          const metadataEntries = doc?.metadata ? Object.entries(doc.metadata) : []

          const linkedInUrl =
            doc && issuer
              ? buildLinkedInAddToProfileUrl({
                  name: doc.title,
                  organizationName: issuer.name,
                  issuedAtUtc: doc.issuedAtUtc,
                  expiresAtUtc: doc.expiresAtUtc,
                  certUrl: currentVerifyUrl,
                  certId: data.documentCode,
                })
              : null

          return (
            <div className="space-y-6">
              {/* Status Hero Banner */}
              <section className={`rounded-lg border p-5 sm:p-6 ${style.banner}`}>
                <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
                  <div className="flex items-start gap-3.5">
                    <StatusIcon className={`mt-0.5 h-6 w-6 shrink-0 ${style.iconColor}`} />
                    <div className="space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <h1 className="text-lg font-semibold tracking-tight text-[var(--text-primary)]">
                          {t(`verify.status.${data.verificationStatus}`)}
                        </h1>
                        <Badge variant={style.badge} className="font-mono text-[11px]">
                          {data.documentCode}
                        </Badge>
                      </div>
                      <p className="text-sm text-[var(--text-secondary)]">
                        {t(`verify.status.${data.verificationStatus}Desc`)}
                      </p>
                      {data.integrityFailureReason && (
                        <p className="font-mono text-xs text-red-700 dark:text-red-300">
                          {data.integrityFailureReason}
                        </p>
                      )}
                    </div>
                  </div>

                  <div className="flex shrink-0 flex-col items-start text-xs text-[var(--text-muted)] tabular-nums sm:items-end">
                    <span>
                      {t('verify.fields.checkedAt')}: {formatDateTime(data.verifiedAtUtc, locale)}
                    </span>
                    {doc && (
                      <span>
                        {t('verify.fields.humanVerifications')}: {data.humanVerificationCount}
                      </span>
                    )}
                  </div>
                </div>
              </section>

              {/* Renewal Chain Alert */}
              {data.renewalChain?.supersededByDocumentCode && (
                <div className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-blue-200 bg-blue-50/70 px-4 py-3 text-sm text-blue-900 dark:border-blue-900/60 dark:bg-blue-950/30 dark:text-blue-200">
                  <span>{t('verify.renewal.superseded')}</span>
                  <Link
                    to={`/verify/${encodeURIComponent(data.renewalChain.supersededByDocumentCode)}`}
                    className="inline-flex items-center gap-1 font-mono text-xs font-semibold underline underline-offset-4"
                  >
                    {data.renewalChain.supersededByDocumentCode}
                    <ExternalLink className="h-3.5 w-3.5" />
                  </Link>
                </div>
              )}

              {data.renewalChain?.renewedFromDocumentCode && (
                <div className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-4 py-2.5 text-xs text-[var(--text-secondary)]">
                  <span>{t('verify.renewal.renewedFrom')}</span>
                  <Link
                    to={`/verify/${encodeURIComponent(data.renewalChain.renewedFromDocumentCode)}`}
                    className="font-mono font-medium text-[var(--text-primary)] underline underline-offset-4"
                  >
                    {data.renewalChain.renewedFromDocumentCode}
                  </Link>
                </div>
              )}

              {/* Main Verification Content */}
              {doc && issuer && (
                <>
                  {/* Action Bar */}
                  <div className="flex flex-wrap items-center gap-2 border-y border-[var(--border-hairline)] py-3">
                    <Button asChild size="sm">
                      <a href={pdfUrl} target="_blank" rel="noopener noreferrer">
                        <FileText className="h-3.5 w-3.5" />
                        <span>{t('verify.actions.downloadPdf')}</span>
                      </a>
                    </Button>
                    <Button asChild variant="secondary" size="sm">
                      <a href={pngUrl} target="_blank" rel="noopener noreferrer">
                        <ImageIcon className="h-3.5 w-3.5" />
                        <span>{t('verify.actions.downloadPng')}</span>
                      </a>
                    </Button>
                    {linkedInUrl && data.verificationStatus === 'Valid' && (
                      <Button asChild variant="secondary" size="sm">
                        <a href={linkedInUrl} target="_blank" rel="noopener noreferrer">
                          <ExternalLink className="h-3.5 w-3.5" />
                          <span>{t('verify.actions.addToLinkedIn')}</span>
                        </a>
                      </Button>
                    )}
                    <Button variant="outline" size="sm" onClick={() => void copyToClipboard(currentVerifyUrl)}>
                      <Link2 className="h-3.5 w-3.5" />
                      <span>{t('verify.actions.copyLink')}</span>
                    </Button>
                    <Button variant="outline" size="sm" onClick={() => setEmbedOpen(true)}>
                      <Code2 className="h-3.5 w-3.5" />
                      <span>{t('verify.actions.embedBadge')}</span>
                    </Button>
                    <Button variant="ghost" size="sm" className="ml-auto text-[var(--text-muted)]" onClick={() => setFraudOpen(true)}>
                      <Flag className="h-3.5 w-3.5" />
                      <span>{t('fraud.reportButton')}</span>
                    </Button>
                  </div>

                  {/* Two-Column Body: Live Preview + Details/Issuer */}
                  <div className="grid gap-8 lg:grid-cols-12">
                    {/* Left: Live Rendered Document Preview */}
                    <div className="space-y-3 lg:col-span-7">
                      <p className="text-xs font-medium uppercase tracking-wider text-[var(--text-muted)]">
                        {t('verify.previewTitle')}
                      </p>
                      <div className="overflow-hidden rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)]">
                        {!previewFailed ? (
                          <img
                            src={pngUrl}
                            alt={doc.title}
                            onError={() => setPreviewFailed(true)}
                            className="block w-full object-contain"
                          />
                        ) : (
                          <div className="flex flex-col items-center justify-center gap-2 px-6 py-16 text-center text-sm text-[var(--text-muted)]">
                            <FileText className="h-7 w-7" />
                            <p>{t('verify.previewUnavailable')}</p>
                          </div>
                        )}
                      </div>
                    </div>

                    {/* Right: Credential Details & Issuer Trust Seal */}
                    <div className="space-y-6 lg:col-span-5">
                      {/* Credential Summary */}
                      <div className="space-y-4">
                        <div>
                          <Badge variant="neutral">
                            {t(`verify.categories.${doc.category}`) || doc.category}
                          </Badge>
                          <h2 className="mt-2 text-lg font-semibold tracking-tight text-[var(--text-primary)]">
                            {doc.title}
                          </h2>
                          <p className="mt-1 text-sm text-[var(--text-secondary)]">
                            {t('verify.fields.recipient')}:{' '}
                            <span className="font-medium text-[var(--text-primary)]">{doc.recipientName}</span>
                          </p>
                        </div>

                        <dl className="grid grid-cols-2 gap-3 border-t border-[var(--border-hairline)] pt-4 text-xs">
                          <div>
                            <dt className="text-[var(--text-muted)]">{t('verify.fields.issuedAt')}</dt>
                            <dd className="mt-0.5 font-medium tabular-nums">
                              {formatDate(doc.issuedAtUtc, locale)}
                            </dd>
                          </div>
                          <div>
                            <dt className="text-[var(--text-muted)]">{t('verify.fields.expiresAt')}</dt>
                            <dd className="mt-0.5 font-medium tabular-nums">
                              {doc.expiresAtUtc ? formatDate(doc.expiresAtUtc, locale) : t('common.noExpiration')}
                            </dd>
                          </div>
                        </dl>

                        {doc.revokedAtUtc && (
                          <div className="rounded-md border border-rose-200 bg-rose-50/70 p-3 text-xs text-rose-900 dark:border-rose-900/60 dark:bg-rose-950/30 dark:text-rose-200">
                            <p className="font-semibold">
                              {t('verify.fields.revokedAt')}: {formatDateTime(doc.revokedAtUtc, locale)}
                            </p>
                            {doc.revocationReason && <p className="mt-1">{doc.revocationReason}</p>}
                          </div>
                        )}
                      </div>

                      {/* Issuer Trust Seal */}
                      <div className="space-y-2.5 border-t border-[var(--border-hairline)] pt-5">
                        <p className="text-xs font-medium uppercase tracking-wider text-[var(--text-muted)]">
                          {t('verify.fields.issuer')}
                        </p>
                        <div className="space-y-2">
                          <div className="flex flex-wrap items-center gap-2">
                            <span className="text-sm font-semibold text-[var(--text-primary)]">{issuer.name}</span>
                            <Badge variant={trustTierBadge(issuer.trustTier)}>
                              <BadgeCheck className="h-3.5 w-3.5" />
                              <span>{t(`verify.trustTier.${issuer.trustTier}`)}</span>
                            </Badge>
                          </div>
                          {issuer.legalEntityName && (
                            <p className="text-xs text-[var(--text-secondary)]">{issuer.legalEntityName}</p>
                          )}
                          {issuer.websiteDomain && (
                            <p className="text-xs text-[var(--text-secondary)]">
                              {t('verify.fields.verifiedDomain')}:{' '}
                              <span className="font-mono font-medium text-emerald-700 dark:text-emerald-400">
                                {issuer.websiteDomain}
                              </span>
                            </p>
                          )}
                          <p className="text-xs text-[var(--text-muted)]">
                            {t(`verify.trustTierNotice.${issuer.trustTier}`)}
                          </p>
                        </div>
                      </div>

                      {/* Metadata Attributes */}
                      {metadataEntries.length > 0 && (
                        <div className="space-y-2.5 border-t border-[var(--border-hairline)] pt-5">
                          <p className="text-xs font-medium uppercase tracking-wider text-[var(--text-muted)]">
                            {t('verify.metadataTitle')}
                          </p>
                          <dl className="grid grid-cols-2 gap-3 text-xs">
                            {metadataEntries.map(([key, val]) => (
                              <div key={key} className="rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-3 py-2">
                                <dt className="text-[11px] text-[var(--text-muted)]">{humanizeKey(key)}</dt>
                                <dd className="mt-0.5 break-words font-medium text-[var(--text-primary)] tabular-nums">
                                  {typeof val === 'object' ? JSON.stringify(val) : String(val)}
                                </dd>
                              </div>
                            ))}
                          </dl>
                        </div>
                      )}
                    </div>
                  </div>

                  {/* Collapsible Cryptographic Integrity Proof Panel */}
                  {proof && (
                    <section className="rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
                      <button
                        type="button"
                        onClick={() => setProofExpanded((v) => !v)}
                        className="flex w-full items-center justify-between gap-4 px-5 py-4 text-left cursor-pointer"
                      >
                        <div className="flex items-center gap-3">
                          <KeyRound className="h-4 w-4 text-[var(--text-secondary)]" />
                          <div>
                            <p className="text-sm font-semibold text-[var(--text-primary)]">
                              {t('verify.crypto.title')}
                            </p>
                            <p className="text-xs text-[var(--text-muted)]">{t('verify.crypto.subtitle')}</p>
                          </div>
                        </div>
                        {proofExpanded ? (
                          <ChevronUp className="h-4 w-4 text-[var(--text-muted)]" />
                        ) : (
                          <ChevronDown className="h-4 w-4 text-[var(--text-muted)]" />
                        )}
                      </button>

                      {proofExpanded && (
                        <div className="space-y-4 border-t border-[var(--border-hairline)] px-5 py-4 text-xs">
                          <div className="grid gap-2.5 sm:grid-cols-2">
                            {[
                              { label: t('verify.crypto.contentHash'), ok: proof.contentHashMatches },
                              { label: t('verify.crypto.hmacCheck'), ok: proof.hmacSignatureValid },
                              { label: t('verify.crypto.ed25519Check'), ok: proof.ed25519SignatureValid },
                              { label: t('verify.crypto.statusCheck'), ok: proof.statusSignatureValid },
                            ].map((check) => (
                              <div
                                key={check.label}
                                className="flex items-center justify-between rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-3 py-2"
                              >
                                <span className="text-[var(--text-secondary)]">{check.label}</span>
                                <Badge variant={check.ok ? 'emerald' : 'crimson'}>
                                  {check.ok ? t('verify.crypto.passed') : t('verify.crypto.failed')}
                                </Badge>
                              </div>
                            ))}
                          </div>

                          <div className="space-y-2 font-mono text-[11px]">
                            {proof.payloadSha256 && (
                              <div>
                                <span className="text-[var(--text-muted)]">{t('verify.crypto.payloadHash')}: </span>
                                <span className="break-all text-[var(--text-primary)]">{proof.payloadSha256}</span>
                              </div>
                            )}
                            {proof.signingKeyId && (
                              <div>
                                <span className="text-[var(--text-muted)]">{t('verify.crypto.keyId')}: </span>
                                <span className="break-all text-[var(--text-primary)]">{proof.signingKeyId}</span>
                              </div>
                            )}
                            {proof.ed25519PublicKeyFingerprint && (
                              <div>
                                <span className="text-[var(--text-muted)]">
                                  {t('verify.crypto.publicKeyFingerprint')}:{' '}
                                </span>
                                <span className="break-all text-[var(--text-primary)]">
                                  {proof.ed25519PublicKeyFingerprint}
                                </span>
                              </div>
                            )}
                          </div>

                          <div className="flex flex-wrap gap-2 pt-1">
                            <Button asChild variant="secondary" size="sm">
                              <a href={resolveApiUrl(doc.proofJsonUrl)} target="_blank" rel="noopener noreferrer">
                                <FileJson className="h-3.5 w-3.5" />
                                <span>{t('verify.actions.downloadProof')}</span>
                                <Download className="h-3.5 w-3.5" />
                              </a>
                            </Button>
                            <Button asChild variant="outline" size="sm">
                              <a href={resolveApiUrl(issuer.jwksUrl)} target="_blank" rel="noopener noreferrer">
                                <ShieldCheck className="h-3.5 w-3.5" />
                                <span>{t('verify.actions.viewJwks')}</span>
                              </a>
                            </Button>
                          </div>
                        </div>
                      )}
                    </section>
                  )}
                </>
              )}

              {!doc && (
                <div className="flex justify-end">
                  <Button variant="outline" size="sm" onClick={() => setFraudOpen(true)}>
                    <Flag className="h-3.5 w-3.5" />
                    <span>{t('fraud.reportButton')}</span>
                  </Button>
                </div>
              )}
            </div>
          )
        })()}
      </main>

      {/* Report Suspicious Document Dialog */}
      <Dialog open={fraudOpen} onOpenChange={setFraudOpen}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('fraud.modalTitle')}</DialogTitle>
            <DialogDescription>{t('fraud.modalDesc')}</DialogDescription>
          </DialogHeader>
          <form onSubmit={(e) => void handleSubmitFraudReport(e)} className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="fr-reason">{t('fraud.reasonLabel')}</Label>
              <Select id="fr-reason" value={fraudReason} onChange={(e) => setFraudReason(e.target.value)}>
                {(['SuspectedForgery', 'Impersonation', 'ExpiredMisuse', 'Other'] as const).map((r) => (
                  <option key={r} value={r}>
                    {t(`fraud.reasons.${r}`)}
                  </option>
                ))}
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="fr-details">{t('fraud.detailsLabel')}</Label>
              <Textarea
                id="fr-details"
                value={fraudDetails}
                onChange={(e) => setFraudDetails(e.target.value)}
                placeholder={t('fraud.detailsPlaceholder')}
                required
                minLength={10}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="fr-email">{t('fraud.reporterEmail')}</Label>
              <Input
                id="fr-email"
                type="email"
                value={fraudEmail}
                onChange={(e) => setFraudEmail(e.target.value)}
                placeholder="compliance@company.com"
              />
            </div>
            <div className="flex justify-end gap-2">
              <Button type="button" variant="outline" onClick={() => setFraudOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button type="submit" variant="destructive" disabled={fraudDetails.trim().length < 10 || fraudBusy}>
                {fraudBusy && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('fraud.submit')}</span>
              </Button>
            </div>
          </form>
        </DialogContent>
      </Dialog>

      {/* Embeddable Live Verification Badge Dialog */}
      <Dialog open={embedOpen} onOpenChange={setEmbedOpen}>
        <DialogContent className="max-w-xl">
          <DialogHeader>
            <DialogTitle>{t('verify.embedModal.title')}</DialogTitle>
            <DialogDescription>{t('verify.embedModal.subtitle')}</DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <p className="text-xs font-medium text-[var(--text-secondary)]">{t('verify.embedModal.livePreview')}</p>
              <div className="flex items-center justify-center rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4">
                <img src={badgeSvgUrl} alt={normalizedCode} width={320} height={76} />
              </div>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between">
                <span className="text-xs font-medium text-[var(--text-secondary)]">
                  {t('verify.embedModal.scriptSnippet')}
                </span>
                <Button variant="ghost" size="sm" onClick={() => void copyToClipboard(scriptEmbedSnippet)}>
                  <Copy className="h-3.5 w-3.5" />
                  <span>{t('common.copy')}</span>
                </Button>
              </div>
              <pre className="overflow-x-auto rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 font-mono text-[11px]">
                {scriptEmbedSnippet}
              </pre>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center justify-between">
                <span className="text-xs font-medium text-[var(--text-secondary)]">
                  {t('verify.embedModal.imgSnippet')}
                </span>
                <Button variant="ghost" size="sm" onClick={() => void copyToClipboard(imgEmbedSnippet)}>
                  <Copy className="h-3.5 w-3.5" />
                  <span>{t('common.copy')}</span>
                </Button>
              </div>
              <pre className="overflow-x-auto rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 font-mono text-[11px]">
                {imgEmbedSnippet}
              </pre>
            </div>
          </div>
        </DialogContent>
      </Dialog>
    </div>
  )
}
