import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AlertTriangle,
  BadgeCheck,
  Building2,
  CheckCircle2,
  Copy,
  Download,
  ExternalLink,
  Flag,
  Globe,
  KeyRound,
  Loader2,
  Mail,
  RefreshCw,
  ShieldCheck,
  Upload,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiDownloadBlob, apiRequest, triggerBlobDownload } from '@/lib/api'
import { formatDateTime, validateTurkishVkn } from '@/lib/utils'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import type {
  CorporateEmailConfirmedResponse,
  DnsTokenResponse,
  DnsVerificationResultDto,
  FraudReportDto,
  FraudReportStatus,
  KybRequestDto,
  KybStatus,
  OrganizationProfileDto,
  OtpDispatchResponse,
  SecurityAlertsOverviewDto,
  SigningKeyInfoDto,
  TrustTier,
} from '@/types/api'

function trustBadge(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

function kybStatusBadge(status: KybStatus): 'emerald' | 'amber' | 'rose' {
  if (status === 'Approved') return 'emerald'
  if (status === 'Rejected') return 'rose'
  return 'amber'
}

export function TrustCenterPage() {
  const { refreshUser } = useAuth()
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  // DNS state
  const [dnsToken, setDnsToken] = useState<DnsTokenResponse | null>(null)
  const [dnsCheckResult, setDnsCheckResult] = useState<DnsVerificationResultDto | null>(null)

  // Corporate OTP state
  const [corpEmail, setCorpEmail] = useState('')
  const [otpCode, setOtpCode] = useState('')
  const [otpSentInfo, setOtpSentInfo] = useState<OtpDispatchResponse | null>(null)

  // KYB form state
  const [legalEntityName, setLegalEntityName] = useState('')
  const [taxNumber, setTaxNumber] = useState('')
  const [taxOffice, setTaxOffice] = useState('')
  const [mersisNumber, setMersisNumber] = useState('')
  const [taxCertFile, setTaxCertFile] = useState<File | null>(null)
  const [authLetterFile, setAuthLetterFile] = useState<File | null>(null)

  const { data: profile, isLoading, isError, refetch } = useQuery({
    queryKey: ['organization', 'profile'],
    queryFn: () => apiRequest<OrganizationProfileDto>('/api/organization'),
  })

  const { data: latestKyb } = useQuery({
    queryKey: ['organization', 'kyb-latest'],
    queryFn: async () => {
      const res = await apiRequest<KybRequestDto | undefined>('/api/organization/kyb-request/latest')
      return res ?? null
    },
  })

  const { data: securityAlerts } = useQuery({
    queryKey: ['organization', 'security-alerts'],
    queryFn: () => apiRequest<SecurityAlertsOverviewDto>('/api/organization/security-alerts'),
  })

  const { data: fraudReports } = useQuery({
    queryKey: ['organization', 'fraud-reports'],
    queryFn: () => apiRequest<FraudReportDto[]>('/api/organization/fraud-reports?page=1&pageSize=20'),
  })

  const resolveFraudMutation = useMutation({
    mutationFn: ({ id, newStatus }: { id: string; newStatus: FraudReportStatus }) =>
      apiRequest<FraudReportDto>(`/api/organization/fraud-reports/${id}/resolve`, {
        method: 'POST',
        body: { newStatus, resolutionNote: null },
      }),
    onSuccess: () => {
      toast.success(t('fraud.resolvedToast'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'fraud-reports'] })
      void queryClient.invalidateQueries({ queryKey: ['organization', 'security-alerts'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const copyText = async (value: string) => {
    try {
      await navigator.clipboard.writeText(value)
      toast.success(t('common.copied'))
    } catch {
      toast.error(t('verify.errorFetch'))
    }
  }

  const generateDnsMutation = useMutation({
    mutationFn: () =>
      apiRequest<DnsTokenResponse>('/api/organization/dns-verification/generate', { method: 'POST' }),
    onSuccess: (res) => {
      setDnsToken(res)
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const checkDnsMutation = useMutation({
    mutationFn: () =>
      apiRequest<DnsVerificationResultDto>('/api/organization/dns-verification/check', { method: 'POST' }),
    onSuccess: (res) => {
      setDnsCheckResult(res)
      if (res.isVerified) {
        toast.success(t('trust.dns.verifiedSuccess'))
        void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
        void refreshUser()
      } else {
        toast.info(res.message || t('trust.dns.notFoundYet'))
      }
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const sendOtpMutation = useMutation({
    mutationFn: () =>
      apiRequest<OtpDispatchResponse>('/api/auth/verify-corporate-email/send-otp', {
        method: 'POST',
        body: { corporateEmail: corpEmail.trim() },
      }),
    onSuccess: (res) => {
      setOtpSentInfo(res)
      toast.success(t('trust.otp.sentSuccess', { masked: res.maskedEmail }))
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const confirmOtpMutation = useMutation({
    mutationFn: () =>
      apiRequest<CorporateEmailConfirmedResponse>('/api/auth/verify-corporate-email/confirm', {
        method: 'POST',
        body: { corporateEmail: corpEmail.trim(), otpCode: otpCode.trim() },
      }),
    onSuccess: () => {
      toast.success(t('trust.otp.confirmedSuccess'))
      setOtpCode('')
      setOtpSentInfo(null)
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
      void refreshUser()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const rotateKeyMutation = useMutation({
    mutationFn: () => apiRequest<SigningKeyInfoDto>('/api/organization/signing-keys/rotate', { method: 'POST' }),
    onSuccess: () => {
      toast.success(t('trust.keys.rotated'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const submitKybMutation = useMutation({
    mutationFn: () => {
      if (!taxCertFile) {
        throw new Error('Tax certificate is required')
      }
      const formData = new FormData()
      formData.append('LegalEntityName', legalEntityName.trim())
      formData.append('TaxNumber', taxNumber.trim())
      formData.append('TaxOffice', taxOffice.trim())
      if (mersisNumber.trim()) {
        formData.append('MersisNumber', mersisNumber.trim())
      }
      formData.append('TaxCertificateFile', taxCertFile)
      if (authLetterFile) {
        formData.append('AuthorizationLetterFile', authLetterFile)
      }
      return apiRequest<KybRequestDto>('/api/organization/kyb-request', {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: () => {
      toast.success(t('trust.kyb.submitted'))
      setTaxCertFile(null)
      setAuthLetterFile(null)
      void queryClient.invalidateQueries({ queryKey: ['organization', 'kyb-latest'] })
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const handleDownloadKybFile = async (requestId: string, fileType: 'tax-certificate' | 'authorization-letter') => {
    try {
      const { blob, fileName } = await apiDownloadBlob(
        `/api/organization/kyb-request/${requestId}/files/${fileType}`,
        { fallbackFileName: `${fileType}.pdf` },
      )
      triggerBlobDownload(blob, fileName)
    } catch (err) {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    }
  }

  if (isLoading) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-12 w-72" />
        <Skeleton className="h-44 w-full" />
        <Skeleton className="h-44 w-full" />
      </div>
    )
  }

  if (isError || !profile) {
    return (
      <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
        <span className="flex items-center gap-2">
          <AlertTriangle className="h-4 w-4" />
          {t('dashboard.errorLoad')}
        </span>
        <Button variant="outline" size="sm" onClick={() => void refetch()}>
          {t('common.retry')}
        </Button>
      </div>
    )
  }

  const expectedTxt =
    dnsToken?.expectedTxtValue ??
    (profile.dnsVerificationToken ? `${brandConfig.dnsTxtPrefix}=${profile.dnsVerificationToken}` : null)
  const jwksUrl = `${brandConfig.apiBaseUrl}/api/public/organizations/${profile.slug}/.well-known/jwks.json`
  const vknTouched = taxNumber.trim().length > 0
  const vknValid = validateTurkishVkn(taxNumber)

  return (
    <div className="space-y-8">
      {/* Header + Current Trust Tier */}
      <div className="flex flex-wrap items-start justify-between gap-4 border-b border-[var(--border-hairline)] pb-5">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{t('trust.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('trust.subtitle')}</p>
        </div>
        <div className="flex flex-col items-start gap-1 sm:items-end">
          <span className="text-[11px] uppercase tracking-wider text-[var(--text-muted)]">
            {t('trust.currentTier')}
          </span>
          <Badge variant={trustBadge(profile.trustTier)} className="px-2.5 py-1 text-xs">
            <BadgeCheck className="h-3.5 w-3.5" />
            <span>{t(`verify.trustTier.${profile.trustTier}`)}</span>
          </Badge>
        </div>
      </div>

      {/* Tier 1A & Tier 1B Grid */}
      <div className="grid gap-6 lg:grid-cols-2">
        {/* DNS TXT Verification */}
        <section className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
          <div className="flex items-start justify-between gap-3">
            <div className="flex items-start gap-2.5">
              <Globe className="mt-0.5 h-4 w-4 shrink-0 text-[var(--text-secondary)]" />
              <div>
                <h2 className="text-sm font-semibold">{t('trust.dns.title')}</h2>
                <p className="mt-1 text-xs text-[var(--text-secondary)]">{t('trust.dns.desc')}</p>
              </div>
            </div>
            <Badge variant={profile.dnsVerifiedAtUtc ? 'emerald' : 'amber'}>
              {profile.dnsVerifiedAtUtc ? t('trust.dns.verified') : t('trust.dns.pending')}
            </Badge>
          </div>

          {!profile.websiteDomain ? (
            <p className="rounded-md border border-amber-200 bg-amber-50/70 p-3 text-xs text-amber-900 dark:border-amber-900/60 dark:bg-amber-950/30 dark:text-amber-200">
              {t('trust.dns.missingDomain')}
            </p>
          ) : (
            <div className="space-y-3">
              <div className="flex flex-wrap items-center gap-2">
                <Button
                  size="sm"
                  variant="secondary"
                  disabled={generateDnsMutation.isPending}
                  onClick={() => generateDnsMutation.mutate()}
                >
                  {generateDnsMutation.isPending && <Loader2 className="h-3.5 w-3.5 animate-spin" />}
                  <span>{t('trust.dns.generate')}</span>
                </Button>
                <Button
                  size="sm"
                  disabled={checkDnsMutation.isPending || !expectedTxt}
                  onClick={() => checkDnsMutation.mutate()}
                >
                  {checkDnsMutation.isPending ? (
                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                  ) : (
                    <RefreshCw className="h-3.5 w-3.5" />
                  )}
                  <span>{t('trust.dns.check')}</span>
                </Button>
              </div>

              {expectedTxt && (
                <div className="space-y-2 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 text-xs">
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[var(--text-muted)]">{t('trust.dns.hostSubdomain')}</span>
                    <button
                      type="button"
                      onClick={() => void copyText(dnsToken?.hostSubdomain || `_${brandConfig.dnsTxtPrefix}.${profile.websiteDomain}`)}
                      className="inline-flex items-center gap-1 font-mono text-[11px] hover:underline cursor-pointer"
                    >
                      <span>{dnsToken?.hostSubdomain || `_${brandConfig.dnsTxtPrefix}.${profile.websiteDomain}`}</span>
                      <Copy className="h-3 w-3" />
                    </button>
                  </div>
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[var(--text-muted)]">{t('trust.dns.hostApex')}</span>
                    <span className="font-mono text-[11px]">{profile.websiteDomain}</span>
                  </div>
                  <div className="space-y-1 border-t border-[var(--border-hairline)] pt-2">
                    <div className="flex items-center justify-between">
                      <span className="text-[var(--text-muted)]">{t('trust.dns.txtValue')}</span>
                      <Button variant="ghost" size="sm" className="h-6 px-2" onClick={() => void copyText(expectedTxt)}>
                        <Copy className="h-3 w-3" />
                        <span>{t('common.copy')}</span>
                      </Button>
                    </div>
                    <p className="break-all font-mono text-[11px] text-[var(--text-primary)]">{expectedTxt}</p>
                  </div>
                </div>
              )}

              {dnsCheckResult && dnsCheckResult.observedTxtRecords.length > 0 && (
                <div className="rounded-md border border-[var(--border-hairline)] p-3 text-xs">
                  <p className="mb-1 font-medium text-[var(--text-secondary)]">{t('trust.dns.observed')}</p>
                  <ul className="space-y-1 font-mono text-[11px] text-[var(--text-muted)]">
                    {dnsCheckResult.observedTxtRecords.map((rec, idx) => (
                      <li key={idx} className="break-all">
                        {rec}
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </div>
          )}
        </section>

        {/* Corporate Email OTP */}
        <section className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
          <div className="flex items-start justify-between gap-3">
            <div className="flex items-start gap-2.5">
              <Mail className="mt-0.5 h-4 w-4 shrink-0 text-[var(--text-secondary)]" />
              <div>
                <h2 className="text-sm font-semibold">{t('trust.otp.title')}</h2>
                <p className="mt-1 text-xs text-[var(--text-secondary)]">{t('trust.otp.desc')}</p>
              </div>
            </div>
            {profile.domainEmailVerifiedAtUtc && (
              <Badge variant="emerald">
                <CheckCircle2 className="h-3 w-3" />
                <span>{t('trust.otp.verified')}</span>
              </Badge>
            )}
          </div>

          <div className="space-y-3">
            <div className="space-y-1.5">
              <Label htmlFor="corp-email">{t('trust.otp.emailLabel')}</Label>
              <div className="flex gap-2">
                <Input
                  id="corp-email"
                  type="email"
                  value={corpEmail}
                  onChange={(e) => setCorpEmail(e.target.value)}
                  placeholder={profile.websiteDomain ? `admin@${profile.websiteDomain}` : 'admin@company.com'}
                />
                <Button
                  type="button"
                  variant="secondary"
                  disabled={!corpEmail.trim() || sendOtpMutation.isPending}
                  onClick={() => sendOtpMutation.mutate()}
                >
                  {sendOtpMutation.isPending && <Loader2 className="h-3.5 w-3.5 animate-spin" />}
                  <span>{t('trust.otp.sendOtp')}</span>
                </Button>
              </div>
            </div>

            {otpSentInfo && (
              <div className="space-y-2 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3">
                <Label htmlFor="corp-otp">{t('trust.otp.codeLabel')}</Label>
                <div className="flex gap-2">
                  <Input
                    id="corp-otp"
                    value={otpCode}
                    onChange={(e) => setOtpCode(e.target.value)}
                    maxLength={6}
                    placeholder="123456"
                    className="font-mono tracking-widest"
                  />
                  <Button
                    type="button"
                    disabled={otpCode.trim().length < 6 || confirmOtpMutation.isPending}
                    onClick={() => confirmOtpMutation.mutate()}
                  >
                    {confirmOtpMutation.isPending && <Loader2 className="h-3.5 w-3.5 animate-spin" />}
                    <span>{t('trust.otp.confirmOtp')}</span>
                  </Button>
                </div>
              </div>
            )}
          </div>
        </section>
      </div>

      {/* Ed25519 Key Pair Management */}
      <section className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex items-start gap-2.5">
            <KeyRound className="mt-0.5 h-4 w-4 shrink-0 text-[var(--text-secondary)]" />
            <div>
              <h2 className="text-sm font-semibold">{t('trust.keys.title')}</h2>
              <p className="mt-1 text-xs text-[var(--text-secondary)]">{t('trust.keys.desc')}</p>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button asChild variant="outline" size="sm">
              <a href={jwksUrl} target="_blank" rel="noopener noreferrer">
                <ExternalLink className="h-3.5 w-3.5" />
                <span>{t('trust.keys.viewJwks')}</span>
              </a>
            </Button>
            <Button
              variant="secondary"
              size="sm"
              disabled={rotateKeyMutation.isPending}
              onClick={() => {
                if (window.confirm(t('trust.keys.rotateConfirm'))) {
                  rotateKeyMutation.mutate()
                }
              }}
            >
              {rotateKeyMutation.isPending ? (
                <Loader2 className="h-3.5 w-3.5 animate-spin" />
              ) : (
                <RefreshCw className="h-3.5 w-3.5" />
              )}
              <span>{t('trust.keys.rotate')}</span>
            </Button>
          </div>
        </div>

        <div className="grid gap-3 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3.5 font-mono text-xs sm:grid-cols-2">
          <div>
            <p className="text-[11px] text-[var(--text-muted)]">{t('trust.keys.keyId')}</p>
            <p className="mt-0.5 break-all text-[var(--text-primary)]">{profile.activeSigningKeyId || '—'}</p>
          </div>
          <div>
            <p className="text-[11px] text-[var(--text-muted)]">{t('trust.keys.fingerprint')}</p>
            <p className="mt-0.5 break-all text-[var(--text-primary)]">
              {profile.publicKeyFingerprintSha256 || '—'}
            </p>
          </div>
        </div>
      </section>

      {/* Tier 2 — Official KYB Submission */}
      <section className="space-y-5 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
        <div className="flex items-start gap-2.5">
          <ShieldCheck className="mt-0.5 h-4 w-4 shrink-0 text-blue-600 dark:text-blue-400" />
          <div>
            <h2 className="text-sm font-semibold">{t('trust.kyb.title')}</h2>
            <p className="mt-1 text-xs text-[var(--text-secondary)]">{t('trust.kyb.desc')}</p>
          </div>
        </div>

        {latestKyb && (
          <div className="space-y-3 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4 text-xs">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-semibold text-[var(--text-primary)]">{t('trust.kyb.latestStatus')}</span>
              <Badge variant={kybStatusBadge(latestKyb.status)}>
                {t(`trust.kyb.statuses.${latestKyb.status}`)}
              </Badge>
            </div>
            <div className="grid gap-2 sm:grid-cols-3">
              <div>
                <span className="text-[var(--text-muted)]">{t('trust.kyb.legalEntityName')}: </span>
                <span className="font-medium">{latestKyb.legalEntityName}</span>
              </div>
              <div>
                <span className="text-[var(--text-muted)]">{t('adminKyb.taxNumber')}: </span>
                <span className="font-mono font-medium">{latestKyb.taxNumber}</span>
              </div>
              <div>
                <span className="text-[var(--text-muted)]">{t('adminKyb.submittedAt')}: </span>
                <span className="tabular-nums">{formatDateTime(latestKyb.createdAtUtc, locale)}</span>
              </div>
            </div>
            {latestKyb.reviewNote && (
              <p className="rounded border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-2.5 text-[var(--text-secondary)]">
                {latestKyb.reviewNote}
              </p>
            )}
            <div className="flex flex-wrap gap-2">
              {latestKyb.hasTaxCertificate && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => void handleDownloadKybFile(latestKyb.id, 'tax-certificate')}
                >
                  <Download className="h-3.5 w-3.5" />
                  <span>{t('trust.kyb.downloadTaxCert')}</span>
                </Button>
              )}
              {latestKyb.hasAuthorizationLetter && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => void handleDownloadKybFile(latestKyb.id, 'authorization-letter')}
                >
                  <Download className="h-3.5 w-3.5" />
                  <span>{t('trust.kyb.downloadAuthLetter')}</span>
                </Button>
              )}
            </div>
          </div>
        )}

        {latestKyb?.status !== 'Approved' && (
          <form
            onSubmit={(e) => {
              e.preventDefault()
              submitKybMutation.mutate()
            }}
            className="grid gap-4 sm:grid-cols-2"
          >
            <div className="space-y-1.5 sm:col-span-2">
              <Label htmlFor="kyb-legal">{t('trust.kyb.legalEntityName')}</Label>
              <Input
                id="kyb-legal"
                value={legalEntityName}
                onChange={(e) => setLegalEntityName(e.target.value)}
                placeholder={profile.legalEntityName || profile.name}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="kyb-vkn">{t('trust.kyb.taxNumber')}</Label>
              <Input
                id="kyb-vkn"
                value={taxNumber}
                onChange={(e) => setTaxNumber(e.target.value.replace(/\D/g, '').slice(0, 10))}
                placeholder="1234567890"
                className="font-mono"
                required
              />
              {vknTouched && (
                <p
                  className={`text-xs ${
                    vknValid ? 'text-emerald-600 dark:text-emerald-400' : 'text-rose-600 dark:text-rose-400'
                  }`}
                >
                  {vknValid ? t('trust.kyb.vknValid') : t('trust.kyb.vknInvalid')}
                </p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="kyb-office">{t('trust.kyb.taxOffice')}</Label>
              <Input
                id="kyb-office"
                value={taxOffice}
                onChange={(e) => setTaxOffice(e.target.value)}
                required
              />
            </div>

            <div className="space-y-1.5 sm:col-span-2">
              <Label htmlFor="kyb-mersis">{t('trust.kyb.mersisNumber')}</Label>
              <Input
                id="kyb-mersis"
                value={mersisNumber}
                onChange={(e) => setMersisNumber(e.target.value.replace(/\D/g, '').slice(0, 16))}
                className="font-mono"
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="kyb-tax-file">{t('trust.kyb.taxCertFile')}</Label>
              <Input
                id="kyb-tax-file"
                type="file"
                accept=".pdf,image/png,image/jpeg"
                onChange={(e) => setTaxCertFile(e.target.files?.[0] ?? null)}
                required
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="kyb-auth-file">{t('trust.kyb.authLetterFile')}</Label>
              <Input
                id="kyb-auth-file"
                type="file"
                accept=".pdf,image/png,image/jpeg"
                onChange={(e) => setAuthLetterFile(e.target.files?.[0] ?? null)}
              />
            </div>

            <div className="sm:col-span-2 flex justify-end">
              <Button
                type="submit"
                disabled={
                  submitKybMutation.isPending ||
                  !legalEntityName.trim() ||
                  !taxOffice.trim() ||
                  !vknValid ||
                  !taxCertFile
                }
              >
                {submitKybMutation.isPending ? (
                  <Loader2 className="h-4 w-4 animate-spin" />
                ) : (
                  <Upload className="h-4 w-4" />
                )}
                <span>{t('trust.kyb.submit')}</span>
              </Button>
            </div>
          </form>
        )}
      </section>

      {/* Public Authorized Directory Card */}
      {profile.enablePublicDirectory && (
        <section className="flex flex-wrap items-center justify-between gap-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
          <div className="flex items-start gap-2.5">
            <Building2 className="mt-0.5 h-4 w-4 text-[var(--text-secondary)]" />
            <div>
              <h2 className="text-sm font-semibold">{t('fraud.publicDirectoryCardTitle')}</h2>
              <p className="font-mono text-xs text-[var(--text-muted)]">/directory/{profile.slug}</p>
            </div>
          </div>
          <Button asChild variant="outline" size="sm">
            <Link to={`/directory/${profile.slug}`}>
              <span>{t('fraud.publicDirectoryOpen')}</span>
              <ExternalLink className="h-3.5 w-3.5" />
            </Link>
          </Button>
        </section>
      )}

      {/* Security Alerts & Fraud Reports Queue */}
      <section className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
        <div className="flex items-start gap-2.5">
          <Flag className="mt-0.5 h-4 w-4 shrink-0 text-[var(--text-secondary)]" />
          <div>
            <h2 className="text-sm font-semibold">{t('fraud.alertsTitle')}</h2>
            <p className="mt-0.5 text-xs text-[var(--text-secondary)]">{t('fraud.alertsDesc')}</p>
          </div>
        </div>

        {securityAlerts && (
          <>
            {securityAlerts.hasActiveAnomalyAlert && (
              <div className="flex items-center gap-2 rounded-md border border-amber-200 bg-amber-50/70 px-3.5 py-2.5 text-xs text-amber-900 dark:border-amber-900/60 dark:bg-amber-950/30 dark:text-amber-200">
                <AlertTriangle className="h-4 w-4 shrink-0" />
                <span>{t('fraud.anomalyWarning')}</span>
              </div>
            )}
            <div className="grid grid-cols-3 divide-x divide-[var(--border-hairline)] rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)]">
              <div className="p-3">
                <p className="text-[11px] text-[var(--text-muted)]">{t('fraud.openReports')}</p>
                <p className="mt-0.5 text-lg font-semibold tabular-nums">{securityAlerts.openFraudReportsCount}</p>
              </div>
              <div className="p-3">
                <p className="text-[11px] text-[var(--text-muted)]">{t('fraud.notFound24h')}</p>
                <p className="mt-0.5 text-lg font-semibold tabular-nums">{securityAlerts.notFoundAttemptsLast24Hours}</p>
              </div>
              <div className="p-3">
                <p className="text-[11px] text-[var(--text-muted)]">{t('fraud.suspiciousBursts')}</p>
                <p className="mt-0.5 text-lg font-semibold tabular-nums">{securityAlerts.suspiciousIpBurstsLast24Hours}</p>
              </div>
            </div>
          </>
        )}

        {!fraudReports || fraudReports.length === 0 ? (
          <p className="py-4 text-xs text-[var(--text-muted)]">{t('fraud.noReports')}</p>
        ) : (
          <div className="divide-y divide-[var(--border-hairline)] rounded-md border border-[var(--border-hairline)]">
            {fraudReports.map((rep) => (
              <div key={rep.id} className="flex flex-wrap items-start justify-between gap-3 p-3.5 text-xs">
                <div className="space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-mono font-semibold">{rep.attemptedCode}</span>
                    <Badge variant={rep.status === 'Open' ? 'rose' : rep.status === 'Reviewed' ? 'emerald' : 'neutral'}>
                      {t(`fraud.statuses.${rep.status}`)}
                    </Badge>
                    <span className="text-[var(--text-muted)]">{rep.reasonCategory}</span>
                  </div>
                  <p className="text-[var(--text-secondary)]">{rep.details}</p>
                  <p className="text-[11px] text-[var(--text-muted)] tabular-nums">
                    {formatDateTime(rep.createdAtUtc, locale)}
                    {rep.reporterEmail ? ` · ${rep.reporterEmail}` : ''}
                  </p>
                </div>
                {rep.status === 'Open' && (
                  <div className="flex items-center gap-1.5">
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => resolveFraudMutation.mutate({ id: rep.id, newStatus: 'Reviewed' })}
                    >
                      {t('fraud.markReviewed')}
                    </Button>
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => resolveFraudMutation.mutate({ id: rep.id, newStatus: 'Dismissed' })}
                    >
                      {t('fraud.markDismissed')}
                    </Button>
                  </div>
                )}
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  )
}
