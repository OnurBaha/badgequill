import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  BadgeCheck,
  Copy,
  ExternalLink,
  Eye,
  EyeOff,
  FileText,
  KeyRound,
  Loader2,
  LogOut,
  Mail,
  Save,
  Wallet,
} from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError } from '@/lib/api'
import { buildLinkedInAddToProfileUrl, formatDate } from '@/lib/utils'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import type {
  OtpDispatchResponse,
  ProblemDetailsResponse,
  TrustTier,
  WalletAuthResponse,
  WalletCredentialItemDto,
  WalletOverviewResponse,
  WalletProfileDto,
} from '@/types/api'

const WALLET_TOKEN_KEY = 'bq_wallet_access_token'

async function walletFetch<T>(
  path: string,
  options: { method?: 'GET' | 'POST' | 'PUT'; body?: unknown; token?: string | null } = {},
): Promise<T> {
  const { method = 'GET', body, token } = options
  const headers = new Headers()
  if (body !== undefined) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', `Bearer ${token}`)

  const res = await fetch(`${brandConfig.apiBaseUrl}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  })

  if (!res.ok) {
    let problem: ProblemDetailsResponse | null = null
    try {
      problem = (await res.json()) as ProblemDetailsResponse
    } catch {
      problem = null
    }
    throw new ApiError(res.status, problem?.detail || problem?.title || `HTTP ${res.status}`, problem?.code)
  }

  return (await res.json()) as T
}

function tierVariant(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

export function WalletPage() {
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  const [walletToken, setWalletToken] = useState<string | null>(() => localStorage.getItem(WALLET_TOKEN_KEY))
  const [email, setEmail] = useState('')
  const [otpCode, setOtpCode] = useState('')
  const [otpRequested, setOtpRequested] = useState(false)

  // Profile editor fields
  const [displayName, setDisplayName] = useState('')
  const [headline, setHeadline] = useState('')
  const [publicSlug, setPublicSlug] = useState('')
  const [isPublic, setIsPublic] = useState(false)

  const { data: wallet, isLoading, isError } = useQuery({
    queryKey: ['recipient-wallet', walletToken],
    queryFn: () => walletFetch<WalletOverviewResponse>('/api/wallet/me', { token: walletToken }),
    enabled: Boolean(walletToken),
    retry: false,
  })

  useEffect(() => {
    if (isError && walletToken) {
      localStorage.removeItem(WALLET_TOKEN_KEY)
      setWalletToken(null)
    }
  }, [isError, walletToken])

  useEffect(() => {
    if (!wallet) return
    setDisplayName(wallet.profile.displayName)
    setHeadline(wallet.profile.headline ?? '')
    setPublicSlug(wallet.profile.publicSlug)
    setIsPublic(wallet.profile.isPublicProfileEnabled)
  }, [wallet])

  const requestOtpMutation = useMutation({
    mutationFn: () =>
      walletFetch<OtpDispatchResponse>('/api/public/wallet/request-otp', {
        method: 'POST',
        body: { email: email.trim() },
      }),
    onSuccess: (res) => {
      setOtpRequested(true)
      toast.success(t('wallet.codeSent', { masked: res.maskedEmail }))
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const verifyOtpMutation = useMutation({
    mutationFn: () =>
      walletFetch<WalletAuthResponse>('/api/public/wallet/verify-otp', {
        method: 'POST',
        body: { email: email.trim(), otpCode: otpCode.trim() },
      }),
    onSuccess: (res) => {
      localStorage.setItem(WALLET_TOKEN_KEY, res.accessToken)
      setWalletToken(res.accessToken)
      setOtpCode('')
      setOtpRequested(false)
      toast.success(t('wallet.loggedIn'))
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const saveProfileMutation = useMutation({
    mutationFn: () =>
      walletFetch<WalletProfileDto>('/api/wallet/profile', {
        method: 'PUT',
        token: walletToken,
        body: {
          displayName: displayName.trim(),
          headline: headline.trim() || null,
          publicSlug: publicSlug.trim(),
          isPublicProfileEnabled: isPublic,
        },
      }),
    onSuccess: () => {
      toast.success(t('wallet.profileSaved'))
      void queryClient.invalidateQueries({ queryKey: ['recipient-wallet', walletToken] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const toggleVisMutation = useMutation({
    mutationFn: ({ docId, nextVisible }: { docId: string; nextVisible: boolean }) =>
      walletFetch<WalletCredentialItemDto>(`/api/wallet/documents/${docId}/visibility`, {
        method: 'PUT',
        token: walletToken,
        body: { isPublicInWallet: nextVisible },
      }),
    onSuccess: () => {
      toast.success(t('wallet.visibilityUpdated'))
      void queryClient.invalidateQueries({ queryKey: ['recipient-wallet', walletToken] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const signOutWallet = () => {
    localStorage.removeItem(WALLET_TOKEN_KEY)
    setWalletToken(null)
    toast.success(t('wallet.loggedOut'))
  }

  const publicUrl = wallet ? `${window.location.origin}/u/${wallet.profile.publicSlug}` : ''

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main className="mx-auto max-w-5xl px-4 py-10 sm:px-6 sm:py-14">
        {!walletToken ? (
          <div className="mx-auto max-w-md space-y-6 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-6 sm:p-8">
            <div className="space-y-2">
              <div className="flex h-10 w-10 items-center justify-center rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)]">
                <Wallet className="h-5 w-5" />
              </div>
              <h1 className="text-xl font-semibold tracking-tight">{t('wallet.title')}</h1>
              <p className="text-sm text-[var(--text-secondary)]">{t('wallet.subtitle')}</p>
            </div>

            <div className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="w-email">{t('wallet.emailLabel')}</Label>
                <div className="flex gap-2">
                  <Input
                    id="w-email"
                    type="email"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="name@example.com"
                  />
                  <Button
                    type="button"
                    variant="secondary"
                    disabled={!email.trim() || requestOtpMutation.isPending}
                    onClick={() => requestOtpMutation.mutate()}
                  >
                    {requestOtpMutation.isPending ? (
                      <Loader2 className="h-4 w-4 animate-spin" />
                    ) : (
                      <Mail className="h-4 w-4" />
                    )}
                    <span>{t('wallet.sendCode')}</span>
                  </Button>
                </div>
              </div>

              {otpRequested && (
                <form
                  onSubmit={(e) => {
                    e.preventDefault()
                    verifyOtpMutation.mutate()
                  }}
                  className="space-y-3 border-t border-[var(--border-hairline)] pt-4"
                >
                  <div className="space-y-1.5">
                    <Label htmlFor="w-otp">{t('wallet.codeLabel')}</Label>
                    <Input
                      id="w-otp"
                      value={otpCode}
                      onChange={(e) => setOtpCode(e.target.value.replace(/\D/g, '').slice(0, 6))}
                      placeholder="123456"
                      className="font-mono text-center text-base tracking-[0.25em]"
                      required
                    />
                  </div>
                  <Button
                    type="submit"
                    className="w-full"
                    disabled={otpCode.length !== 6 || verifyOtpMutation.isPending}
                  >
                    {verifyOtpMutation.isPending ? (
                      <Loader2 className="h-4 w-4 animate-spin" />
                    ) : (
                      <KeyRound className="h-4 w-4" />
                    )}
                    <span>{t('wallet.verifyLogin')}</span>
                  </Button>
                </form>
              )}
            </div>
          </div>
        ) : isLoading ? (
          <div className="space-y-4">
            <Skeleton className="h-12 w-72" />
            <Skeleton className="h-44 w-full" />
            <Skeleton className="h-44 w-full" />
          </div>
        ) : wallet ? (
          <div className="space-y-8">
            <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[var(--border-hairline)] pb-5">
              <div>
                <h1 className="text-xl font-semibold tracking-tight">{wallet.profile.displayName}</h1>
                <p className="text-sm text-[var(--text-secondary)]">{wallet.profile.email}</p>
              </div>
              <div className="flex items-center gap-2">
                {wallet.profile.isPublicProfileEnabled && (
                  <Button asChild variant="outline" size="sm">
                    <Link to={`/u/${wallet.profile.publicSlug}`}>
                      <ExternalLink className="h-3.5 w-3.5" />
                      <span>{t('wallet.openPortfolio')}</span>
                    </Link>
                  </Button>
                )}
                <Button variant="ghost" size="sm" onClick={signOutWallet}>
                  <LogOut className="h-3.5 w-3.5" />
                  <span>{t('common.signOut')}</span>
                </Button>
              </div>
            </div>

            {/* Public Portfolio Profile Card */}
            <form
              onSubmit={(e) => {
                e.preventDefault()
                saveProfileMutation.mutate()
              }}
              className="space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5"
            >
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h2 className="text-sm font-semibold">{t('wallet.profileTitle')}</h2>
                {wallet.profile.isPublicProfileEnabled && (
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    onClick={async () => {
                      await navigator.clipboard.writeText(publicUrl)
                      toast.success(t('common.copied'))
                    }}
                  >
                    <Copy className="h-3.5 w-3.5" />
                    <span className="font-mono text-xs">/u/{wallet.profile.publicSlug}</span>
                  </Button>
                )}
              </div>

              <div className="grid gap-3 sm:grid-cols-3">
                <div className="space-y-1">
                  <Label htmlFor="wp-name">{t('wallet.displayName')}</Label>
                  <Input id="wp-name" value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
                </div>
                <div className="space-y-1">
                  <Label htmlFor="wp-headline">{t('wallet.headline')}</Label>
                  <Input id="wp-headline" value={headline} onChange={(e) => setHeadline(e.target.value)} />
                </div>
                <div className="space-y-1">
                  <Label htmlFor="wp-slug">{t('wallet.publicSlug')}</Label>
                  <Input
                    id="wp-slug"
                    value={publicSlug}
                    onChange={(e) => setPublicSlug(e.target.value.toLowerCase())}
                    className="font-mono"
                    required
                  />
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-4 border-t border-[var(--border-hairline)] pt-4">
                <div className="flex items-center gap-3">
                  <Switch checked={isPublic} onCheckedChange={setIsPublic} ariaLabel={t('wallet.enablePublic')} />
                  <div>
                    <p className="text-sm font-medium">{t('wallet.enablePublic')}</p>
                    <p className="text-xs text-[var(--text-muted)]">{t('wallet.enablePublicDesc')}</p>
                  </div>
                </div>
                <Button type="submit" size="sm" disabled={saveProfileMutation.isPending}>
                  {saveProfileMutation.isPending ? (
                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                  ) : (
                    <Save className="h-3.5 w-3.5" />
                  )}
                  <span>{t('wallet.saveProfile')}</span>
                </Button>
              </div>
            </form>

            {/* Credentials List */}
            <section className="space-y-4">
              <h2 className="text-sm font-semibold">
                {t('wallet.myCredentials', { count: wallet.credentials.length })}
              </h2>

              {wallet.credentials.length === 0 ? (
                <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-14 text-center text-sm text-[var(--text-muted)]">
                  {t('wallet.emptyCredentials')}
                </div>
              ) : (
                <div className="grid gap-4 md:grid-cols-2">
                  {wallet.credentials.map((cred) => {
                    const pdfUrl = `${brandConfig.apiBaseUrl}/api/public/verify/${encodeURIComponent(cred.documentCode)}/pdf`
                    const verifyPath = `/verify/${encodeURIComponent(cred.documentCode)}`
                    const linkedIn = buildLinkedInAddToProfileUrl({
                      name: cred.title,
                      organizationName: cred.organizationName,
                      issuedAtUtc: cred.issuedAtUtc,
                      expiresAtUtc: cred.expiresAtUtc,
                      certUrl: `${window.location.origin}${verifyPath}`,
                      certId: cred.documentCode,
                    })

                    return (
                      <article
                        key={cred.documentId}
                        className="flex flex-col justify-between space-y-4 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5"
                      >
                        <div className="space-y-2.5">
                          <div className="flex flex-wrap items-center justify-between gap-2">
                            <Badge variant="neutral">
                              {t(`verify.categories.${cred.category}`) || cred.category}
                            </Badge>
                            <div className="flex items-center gap-1.5">
                              {cred.isExpired && <Badge variant="amber">{t('verify.status.Expired')}</Badge>}
                              <Badge variant={cred.isPublicInWallet ? 'emerald' : 'neutral'}>
                                {cred.isPublicInWallet ? t('wallet.publicBadge') : t('wallet.privateBadge')}
                              </Badge>
                            </div>
                          </div>

                          <div>
                            <h3 className="text-sm font-semibold">{cred.title}</h3>
                            <div className="mt-1 flex flex-wrap items-center gap-1.5 text-xs text-[var(--text-secondary)]">
                              <span>{cred.organizationName}</span>
                              <Badge variant={tierVariant(cred.organizationTrustTier)} className="text-[10px]">
                                <BadgeCheck className="h-3 w-3" />
                                <span>{t(`verify.trustTier.${cred.organizationTrustTier}`)}</span>
                              </Badge>
                            </div>
                          </div>

                          <div className="flex items-center justify-between border-t border-[var(--border-hairline)] pt-2.5 text-xs text-[var(--text-muted)] tabular-nums">
                            <span className="font-mono">{cred.documentCode}</span>
                            <span>{formatDate(cred.issuedAtUtc, locale)}</span>
                          </div>
                        </div>

                        <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                          <div className="flex flex-wrap items-center gap-1.5">
                            <Button asChild size="sm" variant="secondary">
                              <Link to={verifyPath}>
                                <ExternalLink className="h-3.5 w-3.5" />
                                <span>{t('common.verify')}</span>
                              </Link>
                            </Button>
                            <Button asChild size="sm" variant="outline">
                              <a href={pdfUrl} target="_blank" rel="noopener noreferrer">
                                <FileText className="h-3.5 w-3.5" />
                                <span>PDF</span>
                              </a>
                            </Button>
                            {!cred.isExpired && (
                              <Button asChild size="sm" variant="outline">
                                <a href={linkedIn} target="_blank" rel="noopener noreferrer">
                                  <span>LinkedIn</span>
                                </a>
                              </Button>
                            )}
                          </div>

                          <Button
                            type="button"
                            size="icon"
                            variant="ghost"
                            className="h-8 w-8"
                            title={cred.isPublicInWallet ? t('wallet.privateBadge') : t('wallet.publicBadge')}
                            onClick={() =>
                              toggleVisMutation.mutate({
                                docId: cred.documentId,
                                nextVisible: !cred.isPublicInWallet,
                              })
                            }
                          >
                            {cred.isPublicInWallet ? <Eye className="h-4 w-4" /> : <EyeOff className="h-4 w-4" />}
                          </Button>
                        </div>
                      </article>
                    )
                  })}
                </div>
              )}
            </section>
          </div>
        ) : null}
      </main>
    </div>
  )
}
