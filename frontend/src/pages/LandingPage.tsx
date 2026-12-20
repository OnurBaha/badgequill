import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import {
  ArrowRight,
  Award,
  Building2,
  FileCheck2,
  KeyRound,
  QrCode,
  Search,
  ShieldCheck,
  Wrench,
} from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { PublicHeader } from '@/components/layout/PublicHeader'
import { QrScannerModal } from '@/components/verify/QrScannerModal'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'

export function LandingPage() {
  const { t } = useI18n()
  const navigate = useNavigate()
  const [code, setCode] = useState('')
  const [scannerOpen, setScannerOpen] = useState(false)

  const navigateToVerify = (rawCode: string, source: 'DirectLink' | 'QrScan' = 'DirectLink') => {
    const cleaned = rawCode.trim().toUpperCase()
    if (!cleaned) {
      toast.error(t('landing.validationEmptyCode'))
      return
    }
    const query = source === 'QrScan' ? '?source=QrScan' : ''
    navigate(`/verify/${encodeURIComponent(cleaned)}${query}`)
  }

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    navigateToVerify(code)
  }

  const verticals = [
    { icon: <Award className="h-4 w-4" />, title: t('landing.vCertTitle'), desc: t('landing.vCertDesc') },
    { icon: <FileCheck2 className="h-4 w-4" />, title: t('landing.vHrTitle'), desc: t('landing.vHrDesc') },
    { icon: <Building2 className="h-4 w-4" />, title: t('landing.vAuthTitle'), desc: t('landing.vAuthDesc') },
    { icon: <Wrench className="h-4 w-4" />, title: t('landing.vWarrantyTitle'), desc: t('landing.vWarrantyDesc') },
  ]

  return (
    <div className="min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      <PublicHeader />

      <main>
        {/* Hero + Instant Verification Bar */}
        <section className="border-b border-[var(--border-hairline)]">
          <div className="mx-auto max-w-4xl px-4 py-16 text-center sm:px-6 sm:py-24">
            <p className="inline-flex items-center gap-2 rounded-full border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-3 py-1 text-xs font-medium text-[var(--text-secondary)]">
              <ShieldCheck className="h-3.5 w-3.5 text-emerald-600 dark:text-emerald-400" />
              <span>{t('landing.eyebrow')}</span>
            </p>

            <h1 className="mx-auto mt-6 max-w-3xl text-3xl font-semibold tracking-tight text-[var(--text-primary)] sm:text-5xl sm:leading-[1.12]">
              {t('landing.heroTitle')}
            </h1>

            <p className="mx-auto mt-4 max-w-2xl text-base text-[var(--text-secondary)] sm:text-lg">
              {t('landing.heroSubtitle')}
            </p>

            <form
              onSubmit={handleSubmit}
              className="mx-auto mt-8 flex max-w-xl flex-col gap-2 sm:flex-row"
            >
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
                <Input
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                  placeholder={t('landing.codePlaceholder', { sample: brandConfig.sampleValidCode })}
                  aria-label={t('verify.fields.documentCode')}
                  className="h-11 pl-9 font-mono text-sm uppercase"
                />
              </div>

              <div className="flex gap-2">
                <Button type="submit" size="lg" className="h-11 flex-1 sm:flex-none">
                  <span>{t('landing.verifyButton')}</span>
                  <ArrowRight className="h-4 w-4" />
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  size="lg"
                  onClick={() => setScannerOpen(true)}
                  className="h-11"
                >
                  <QrCode className="h-4 w-4" />
                  <span>{t('landing.scanQrButton')}</span>
                </Button>
              </div>
            </form>

            <div className="mt-4 flex flex-wrap items-center justify-center gap-2 text-xs text-[var(--text-muted)]">
              <span>{t('landing.trySample')}</span>
              <button
                type="button"
                onClick={() => navigateToVerify(brandConfig.sampleValidCode)}
                className="rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-2 py-0.5 font-mono text-[11px] text-[var(--text-primary)] transition-colors hover:border-[var(--border-strong)] cursor-pointer"
              >
                {brandConfig.sampleValidCode}
              </button>
            </div>
          </div>
        </section>

        {/* 4 B2B Verticals */}
        <section className="border-b border-[var(--border-hairline)]">
          <div className="mx-auto max-w-6xl px-4 py-14 sm:px-6 sm:py-20">
            <div className="max-w-2xl">
              <h2 className="text-xl font-semibold tracking-tight sm:text-2xl">
                {t('landing.verticalsTitle')}
              </h2>
              <p className="mt-2 text-sm text-[var(--text-secondary)]">
                {t('landing.verticalsSubtitle')}
              </p>
            </div>

            <div className="mt-10 grid divide-y border-y border-[var(--border-hairline)] sm:grid-cols-2 sm:divide-y-0 lg:grid-cols-4 lg:divide-x">
              {verticals.map((v) => (
                <div key={v.title} className="space-y-2.5 p-5">
                  <div className="flex h-8 w-8 items-center justify-center rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] text-[var(--text-primary)]">
                    {v.icon}
                  </div>
                  <h3 className="text-sm font-semibold text-[var(--text-primary)]">{v.title}</h3>
                  <p className="text-xs leading-relaxed text-[var(--text-secondary)]">{v.desc}</p>
                </div>
              ))}
            </div>
          </div>
        </section>

        {/* Two-Layer Trust Architecture */}
        <section>
          <div className="mx-auto max-w-6xl px-4 py-14 sm:px-6 sm:py-20">
            <h2 className="text-xl font-semibold tracking-tight sm:text-2xl">
              {t('landing.trustLayerTitle')}
            </h2>

            <div className="mt-8 grid gap-6 md:grid-cols-2">
              <div className="rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-6">
                <div className="flex items-center gap-2.5 text-sm font-semibold">
                  <KeyRound className="h-4 w-4 text-emerald-600 dark:text-emerald-400" />
                  <span>{t('landing.layerATitle')}</span>
                </div>
                <p className="mt-3 text-sm leading-relaxed text-[var(--text-secondary)]">
                  {t('landing.layerADesc')}
                </p>
              </div>

              <div className="rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-6">
                <div className="flex items-center gap-2.5 text-sm font-semibold">
                  <ShieldCheck className="h-4 w-4 text-blue-600 dark:text-blue-400" />
                  <span>{t('landing.layerBTitle')}</span>
                </div>
                <p className="mt-3 text-sm leading-relaxed text-[var(--text-secondary)]">
                  {t('landing.layerBDesc')}
                </p>
              </div>
            </div>
          </div>
        </section>
      </main>

      <footer className="border-t border-[var(--border-hairline)] py-6 text-center text-xs text-[var(--text-muted)]">
        © 2026 {brandConfig.studioName} · {brandConfig.brandName}
      </footer>

      <QrScannerModal
        open={scannerOpen}
        onOpenChange={setScannerOpen}
        onCodeDetected={(detected) => navigateToVerify(detected, 'QrScan')}
      />
    </div>
  )
}
