import { useLayoutEffect, useMemo, useRef, useState } from 'react'
import { brandConfig } from '@/config/brand'
import { PRESET_MAP, type PresetThemeId } from '@/config/templatePresets'
import type { DocumentCategory, TemplateOrientation, TrustTier } from '@/types/api'

export interface TemplatePreviewProps {
  presetTheme: PresetThemeId
  orientation: TemplateOrientation
  category: DocumentCategory
  title: string
  recipientName?: string
  organizationName?: string
  verifiedDomain?: string | null
  trustTier?: TrustTier
  accentColor?: string
  bilingual?: boolean
  secondaryTitle?: string
  documentCode?: string
  issuedDateLabel?: string
  expiresDateLabel?: string | null
  primarySignerName?: string | null
  primarySignerTitle?: string | null
  secondarySignerName?: string | null
  secondarySignerTitle?: string | null
  metadata?: ReadonlyArray<{ label: string; value: string }>
  className?: string
}

function buildOrgMonogram(name: string): string {
  const parts = name
    .split(/[\s\-&/]+/)
    .map((p) => p.trim())
    .filter((p) => p.length > 0 && /[A-Za-z0-9]/.test(p[0] ?? ''))
  if (parts.length >= 2) {
    return `${parts[0]![0]}${parts[1]![0]}`.toUpperCase()
  }
  return name.slice(0, 2).toUpperCase() || 'BQ'
}

function resolveAccent(candidate: string | undefined, presetDefault: string): string {
  if (!candidate || candidate.toUpperCase() === '#0F172A') {
    return presetDefault
  }
  return /^#[0-9a-fA-F]{6}$/.test(candidate) ? candidate : presetDefault
}

function formatCategoryUpper(category: DocumentCategory): string {
  switch (category) {
    case 'Certificate':
      return 'CERTIFICATE'
    case 'HrDocument':
      return 'HR & COMPLIANCE DOCUMENT'
    case 'Authorization':
      return 'OFFICIAL AUTHORIZATION'
    case 'WarrantyService':
      return 'CALIBRATION & SERVICE CERTIFICATE'
  }
}

function formatTrustUpper(tier: TrustTier): string {
  switch (tier) {
    case 'OfficiallyVerified':
      return 'OFFICIALLY VERIFIED'
    case 'DomainVerified':
      return 'DOMAIN VERIFIED'
    default:
      return 'VERIFIED CREDENTIAL'
  }
}

function ScallopedSealSvg({ primary, core, size = 60 }: { primary: string; core: string; size?: number }) {
  const points = useMemo(() => {
    const pts: string[] = []
    const spikes = 16
    for (let i = 0; i < spikes * 2; i++) {
      const r = i % 2 === 0 ? 46 : 39
      const angle = (Math.PI * i) / spikes
      pts.push(`${(50 + r * Math.cos(angle)).toFixed(1)},${(50 + r * Math.sin(angle)).toFixed(1)}`)
    }
    return pts.join(' ')
  }, [])

  return (
    <svg viewBox="0 0 100 100" width={size} height={size} aria-hidden="true">
      <polygon points={points} fill={primary} />
      <circle cx="50" cy="50" r="32" fill={core} stroke="#FFFFFF" strokeWidth="1.5" opacity="0.95" />
      <circle cx="50" cy="50" r="27" fill="none" stroke={primary} strokeWidth="1.2" strokeDasharray="2.5 2.5" />
      <path
        d="M 38 51 L 46 59 L 63 42"
        fill="none"
        stroke={primary}
        strokeWidth="4.2"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  )
}

function VectorQrGraphic({ size = 48 }: { size?: number }) {
  // Crisp geometric QR matrix mimicking real ECC-Q verification code
  return (
    <svg viewBox="0 0 29 29" width={size} height={size} shapeRendering="crispEdges" aria-hidden="true">
      <rect width="29" height="29" fill="#FFFFFF" />
      {/* Finder patterns */}
      <path fill="#0F172A" d="M2,2h7v7H2zM3,3v5h5V3zM4,4h3v3H4z" />
      <path fill="#0F172A" d="M20,2h7v7h-7zM21,3v5h5V3zM22,4h3v3h-3z" />
      <path fill="#0F172A" d="M2,20h7v7H2zM3,21v5h5v-5zM4,22h3v3H4z" />
      {/* Deterministic data modules */}
      <path
        fill="#0F172A"
        d="M11,2h2v2h-2zM15,2h1v3h-1zM17,3h2v2h-2zM11,6h3v1h-3zM16,6h2v2h-2zM2,11h3v2H2zM7,11h2v3H7zM11,9h2v4h-2zM14,10h3v2h-3zM19,11h3v2h-3zM24,11h3v2h-3zM4,15h2v3H4zM9,15h4v2H9zM15,14h2v3h-2zM18,15h3v3h-3zM23,15h2v2h-2zM26,16h1v3h-1zM11,19h2v3h-2zM15,19h3v2h-3zM20,20h2v3h-2zM24,20h3v2h-3zM11,24h3v3h-3zM16,23h2v4h-2zM21,25h3v2h-3zM25,24h2v3h-2z"
      />
    </svg>
  )
}

/**
 * Pure 1:1 A4-scaled visual preview renderer mirroring QuestPdfDocumentRenderer.cs
 * across all 10 curated institutional presets (Landscape 842x595 & Portrait 595x842).
 * Scales smoothly via ResizeObserver so gallery miniatures, Studio canvas, and full modals
 * look razor-sharp with identical proportions and zero text clipping.
 */
export function TemplatePreviewCard({
  presetTheme,
  orientation,
  category,
  title,
  recipientName = 'Ahmet Emre Çelik',
  organizationName = 'Kalibre Akademi & İSG Merkezi',
  verifiedDomain = 'kalibreakademi.com',
  trustTier = 'OfficiallyVerified',
  accentColor,
  bilingual = false,
  secondaryTitle = '',
  documentCode = brandConfig.sampleValidCode,
  issuedDateLabel = '16 Dec 2026',
  expiresDateLabel = null,
  primarySignerName = 'Dr. Kerem Aydın',
  primarySignerTitle = 'Eğitim ve İSG Direktörü',
  secondarySignerName = null,
  secondarySignerTitle = null,
  metadata,
  className = '',
}: TemplatePreviewProps) {
  const wrapperRef = useRef<HTMLDivElement | null>(null)
  const isLandscape = orientation === 'Landscape'
  const virtualW = isLandscape ? 842 : 595
  const virtualH = isLandscape ? 595 : 842

  const [scale, setScale] = useState(0.42)

  useLayoutEffect(() => {
    const el = wrapperRef.current
    if (!el) return

    const update = () => {
      const width = el.getBoundingClientRect().width
      if (width > 0) {
        setScale(width / virtualW)
      }
    }

    update()
    const observer = new ResizeObserver(update)
    observer.observe(el)
    return () => observer.disconnect()
  }, [virtualW])

  const presetDef = PRESET_MAP[presetTheme] ?? PRESET_MAP['royal-prestige']
  const accent = resolveAccent(accentColor, presetDef.defaultAccent)
  const monogram = buildOrgMonogram(organizationName)
  const metrics = metadata && metadata.length > 0 ? metadata : presetDef.sampleMetadata

  return (
    <div
      ref={wrapperRef}
      className={`relative w-full overflow-hidden select-none ${className}`}
      style={{ aspectRatio: `${virtualW} / ${virtualH}` }}
    >
      <div
        style={{
          width: `${virtualW}px`,
          height: `${virtualH}px`,
          transform: `scale(${scale})`,
          transformOrigin: 'top left',
          fontFamily: "'Inter', Arial, sans-serif",
        }}
        className="relative overflow-hidden"
      >
        {/* Render exact preset architecture */}
        {(presetTheme === 'royal-prestige' ||
          presetTheme === 'emerald-accreditation' ||
          presetTheme === 'crimson-honor') && (
          <OrnateDiplomaCanvas
            w={virtualW}
            h={virtualH}
            isLandscape={isLandscape}
            presetTheme={presetTheme}
            accent={accent}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            trustTier={trustTier}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
            secondarySignerName={secondarySignerName}
            secondarySignerTitle={secondarySignerTitle}
          />
        )}

        {presetTheme === 'swiss-editorial' && (
          <SwissEditorialCanvas
            w={virtualW}
            h={virtualH}
            isLandscape={isLandscape}
            accent={accent}
            monogram={monogram}
            category={category}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            trustTier={trustTier}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            issuedDateLabel={issuedDateLabel}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
            secondarySignerName={secondarySignerName}
            secondarySignerTitle={secondarySignerTitle}
          />
        )}

        {(presetTheme === 'obsidian-platinum' || presetTheme === 'midnight-cyber') && (
          <DarkLuxuryCanvas
            w={virtualW}
            h={virtualH}
            isLandscape={isLandscape}
            isCyber={presetTheme === 'midnight-cyber'}
            accent={accent}
            monogram={monogram}
            category={category}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            trustTier={trustTier}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
            secondarySignerName={secondarySignerName}
            secondarySignerTitle={secondarySignerTitle}
          />
        )}

        {presetTheme === 'official-guilloche' && (
          <OfficialGuillocheCanvas
            w={virtualW}
            isLandscape={isLandscape}
            navy={accent}
            monogram={monogram}
            category={category}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            trustTier={trustTier}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            issuedDateLabel={issuedDateLabel}
            expiresDateLabel={expiresDateLabel}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
            secondarySignerName={secondarySignerName}
            secondarySignerTitle={secondarySignerTitle}
          />
        )}

        {presetTheme === 'executive-letterhead' && (
          <ExecutiveLetterheadCanvas
            w={virtualW}
            h={virtualH}
            isLandscape={isLandscape}
            accent={accent}
            monogram={monogram}
            category={category}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            trustTier={trustTier}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            issuedDateLabel={issuedDateLabel}
            expiresDateLabel={expiresDateLabel}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
          />
        )}

        {presetTheme === 'arctic-calibration' && (
          <ArcticCalibrationCanvas
            w={virtualW}
            isLandscape={isLandscape}
            steel={accent}
            monogram={monogram}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            issuedDateLabel={issuedDateLabel}
            expiresDateLabel={expiresDateLabel}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
          />
        )}

        {presetTheme === 'minimal-atelier' && (
          <MinimalAtelierCanvas
            w={virtualW}
            h={virtualH}
            isLandscape={isLandscape}
            ink={accent}
            category={category}
            organizationName={organizationName}
            verifiedDomain={verifiedDomain}
            title={title}
            recipientName={recipientName}
            bilingual={bilingual}
            secondaryTitle={secondaryTitle}
            documentCode={documentCode}
            metrics={metrics}
            primarySignerName={primarySignerName}
            primarySignerTitle={primarySignerTitle}
          />
        )}
      </div>
    </div>
  )
}

/* ============================================================================
   1, 6, 7: ORNATE DIPLOMA FAMILY (ROYAL PRESTIGE / EMERALD / CRIMSON HONOR)
   ============================================================================ */
function OrnateDiplomaCanvas({
  w,
  h,
  isLandscape,
  presetTheme,
  accent,
  organizationName,
  verifiedDomain,
  trustTier,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  metrics,
  primarySignerName,
  primarySignerTitle,
  secondarySignerName,
  secondarySignerTitle,
}: {
  w: number
  h: number
  isLandscape: boolean
  presetTheme: 'royal-prestige' | 'emerald-accreditation' | 'crimson-honor'
  accent: string
  organizationName: string
  verifiedDomain: string | null
  trustTier: TrustTier
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
  secondarySignerName: string | null
  secondarySignerTitle: string | null
}) {
  const palette =
    presetTheme === 'emerald-accreditation'
      ? {
          paper: '#F7FAF8',
          outer: '#064E3B',
          gold: '#C8A45D',
          ink: '#064E3B',
          subAccent: '#B8934A',
          badgeBg: '#ECFDF5',
          cardBg: '#F0F7F4',
          cardBorder: '#B7D9C9',
          sealPrimary: '#065F46',
          sealCore: '#B8934A',
          banner: bilingual
            ? 'OFFICIAL ACCREDITATION • RESMİ AKREDİTASYON'
            : 'OFFICIAL ACCREDITATION RECORD',
        }
      : presetTheme === 'crimson-honor'
        ? {
            paper: '#FCF9F4',
            outer: accent,
            gold: '#C6A15B',
            ink: '#5C0F20',
            subAccent: '#C6A15B',
            badgeBg: '#FDF2F4',
            cardBg: '#FAF4EF',
            cardBorder: '#E4C7C9',
            sealPrimary: '#7F1D1D',
            sealCore: '#C6A15B',
            banner: bilingual
              ? 'DIPLOMA OF HONOR • ONUR VE BAŞARI DİPLOMASI'
              : 'DIPLOMA OF DISTINCTION & HONOR',
          }
        : {
            paper: '#FDFBF7',
            outer: '#0F1D3A',
            gold: accent,
            ink: '#0F1D3A',
            subAccent: '#927234',
            badgeBg: '#F7F1E3',
            cardBg: '#FAF6EC',
            cardBorder: '#E5D5B0',
            sealPrimary: accent,
            sealCore: '#0F1D3A',
            banner: bilingual
              ? 'CERTIFICATE OF ACHIEVEMENT • BAŞARI SERTİFİKASI'
              : 'CERTIFICATE OF ACHIEVEMENT',
          }

  const cx = w / 2
  const cy = h / 2

  return (
    <div className="relative h-full w-full" style={{ backgroundColor: palette.paper }}>
      {/* Ornate triple frame & rosette watermark */}
      <svg viewBox={`0 0 ${w} ${h}`} className="pointer-events-none absolute inset-0 h-full w-full">
        <g opacity="0.06" stroke={palette.gold} fill="none" strokeWidth="1">
          <circle cx={cx} cy={cy} r="148" />
          <circle cx={cx} cy={cy} r="126" strokeDasharray="4 4" />
          <circle cx={cx} cy={cy} r="94" />
          <polygon points={`${cx},${cy - 138} ${cx + 120},${cy + 69} ${cx - 120},${cy + 69}`} />
          <polygon points={`${cx},${cy + 138} ${cx + 120},${cy - 69} ${cx - 120},${cy - 69}`} />
        </g>
        <rect x="18" y="18" width={w - 36} height={h - 36} fill="none" stroke={palette.gold} strokeWidth="2.2" />
        <rect x="24" y="24" width={w - 48} height={h - 48} fill="none" stroke={palette.outer} strokeWidth="1.2" />
        <rect x="30" y="30" width={w - 60} height={h - 60} fill="none" stroke={palette.gold} strokeWidth="0.7" opacity="0.75" />
        <path d="M 18 52 L 18 18 L 52 18" fill="none" stroke={palette.gold} strokeWidth="4.2" />
        <path d={`M ${w - 52} 18 L ${w - 18} 18 L ${w - 18} 52`} fill="none" stroke={palette.gold} strokeWidth="4.2" />
        <path d={`M 18 ${h - 52} L 18 ${h - 18} L 52 ${h - 18}`} fill="none" stroke={palette.gold} strokeWidth="4.2" />
        <path d={`M ${w - 52} ${h - 18} L ${w - 18} ${h - 18} L ${w - 18} ${h - 52}`} fill="none" stroke={palette.gold} strokeWidth="4.2" />
        <polygon points="36,30 42,36 36,42 30,36" fill={palette.gold} />
        <polygon points={`${w - 36},30 ${w - 30},36 ${w - 36},42 ${w - 42},36`} fill={palette.gold} />
        <polygon points={`36,${h - 42} 42,${h - 36} 36,${h - 30} 30,${h - 36}`} fill={palette.gold} />
        <polygon points={`${w - 36},${h - 42} ${w - 30},${h - 36} ${w - 36},${h - 30} ${w - 42},${h - 36}`} fill={palette.gold} />
      </svg>

      <div
        className="relative flex h-full flex-col items-center justify-between text-center"
        style={{ padding: isLandscape ? '42px 58px' : '54px 44px' }}
      >
        <div className="flex flex-col items-center gap-3">
          <div
            className="rounded-full border px-4 py-1 text-[8px] font-bold tracking-[0.1em] uppercase"
            style={{
              backgroundColor: palette.badgeBg,
              borderColor: palette.subAccent,
              color: palette.ink,
            }}
          >
            ★ {formatTrustUpper(trustTier)} • {organizationName.toUpperCase()}
          </div>
          <p
            className="text-[12px] tracking-[0.2em] uppercase"
            style={{ fontFamily: "Georgia, 'Times New Roman', serif", color: palette.ink }}
          >
            {palette.banner}
          </p>
          <div className="h-[1px] w-28" style={{ backgroundColor: palette.gold }} />
        </div>

        <div className="flex flex-col items-center gap-2.5">
          <p
            className="text-[13px] italic text-slate-500"
            style={{ fontFamily: "Georgia, 'Times New Roman', serif" }}
          >
            This distinction is proudly awarded to
          </p>
          <h2
            className="font-bold tracking-tight"
            style={{
              fontFamily: "Georgia, 'Times New Roman', serif",
              fontSize: isLandscape ? '38px' : '32px',
              lineHeight: 1.12,
              color: palette.ink,
            }}
          >
            {recipientName}
          </h2>
          <p className="mt-1 text-[11px] text-slate-500">
            for successfully completing all milestones and official verification requirements of
          </p>
          <h3
            className="max-w-[640px] font-bold"
            style={{
              fontFamily: "Georgia, 'Times New Roman', serif",
              fontSize: isLandscape ? '21px' : '18px',
              color: palette.ink,
            }}
          >
            {title}
          </h3>
          {bilingual && secondaryTitle.trim() && (
            <p
              className="text-[13px] italic text-slate-500"
              style={{ fontFamily: "Georgia, 'Times New Roman', serif" }}
            >
              {secondaryTitle}
            </p>
          )}

          <div
            className="mt-3 flex items-center divide-x rounded border px-4 py-2"
            style={{
              backgroundColor: palette.cardBg,
              borderColor: palette.cardBorder,
            }}
          >
            {metrics.slice(0, 3).map((m) => (
              <div key={m.label} className="px-5 text-center" style={{ borderColor: palette.cardBorder }}>
                <p
                  className="text-[7px] font-bold tracking-[0.1em] uppercase"
                  style={{ color: palette.subAccent }}
                >
                  {m.label}
                </p>
                <p className="mt-0.5 text-[11px] font-bold" style={{ color: palette.ink }}>
                  {m.value}
                </p>
              </div>
            ))}
          </div>
        </div>

        {/* Footer */}
        <div className="flex w-full items-end justify-between gap-4">
          <div className="flex flex-1 items-end gap-6 text-left">
            <SignerView
              name={primarySignerName || 'Authorized Director'}
              role={primarySignerTitle || organizationName}
              ink={palette.ink}
              rule={palette.subAccent}
              isDark={false}
            />
            {secondarySignerName && isLandscape && (
              <SignerView
                name={secondarySignerName}
                role={secondarySignerTitle || ''}
                ink={palette.ink}
                rule={palette.subAccent}
                isDark={false}
              />
            )}
          </div>

          <div className="shrink-0">
            <ScallopedSealSvg primary={palette.sealPrimary} core={palette.sealCore} size={62} />
          </div>

          <div className="flex flex-1 justify-end">
            <div
              className="flex items-center gap-2.5 rounded border bg-white px-2.5 py-2"
              style={{ borderColor: palette.cardBorder }}
            >
              <div className="text-right">
                <p className="text-[7px] font-bold tracking-[0.08em] uppercase" style={{ color: palette.subAccent }}>
                  SCAN TO VERIFY LIVE
                </p>
                <p className="font-mono text-[9.5px] font-bold" style={{ color: palette.ink }}>
                  {documentCode}
                </p>
                <p className="text-[7px] text-slate-400">{verifiedDomain || brandConfig.brandName}</p>
              </div>
              <VectorQrGraphic size={46} />
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   2: SWISS EDITORIAL & EMERALD SEAL
   ============================================================================ */
function SwissEditorialCanvas({
  w,
  h,
  isLandscape,
  accent,
  monogram,
  category,
  organizationName,
  verifiedDomain,
  trustTier,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  issuedDateLabel,
  metrics,
  primarySignerName,
  primarySignerTitle,
  secondarySignerName,
  secondarySignerTitle,
}: {
  w: number
  h: number
  isLandscape: boolean
  accent: string
  monogram: string
  category: DocumentCategory
  organizationName: string
  verifiedDomain: string | null
  trustTier: TrustTier
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  issuedDateLabel: string
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
  secondarySignerName: string | null
  secondarySignerTitle: string | null
}) {
  if (!isLandscape) {
    return (
      <div className="flex h-full w-full flex-col bg-white text-slate-900">
        <div className="flex items-center justify-between bg-[#0B1220] px-9 py-6 text-white">
          <div className="flex items-center gap-3.5">
            <div
              className="flex h-11 w-11 items-center justify-center rounded font-bold text-[#0B1220]"
              style={{ backgroundColor: accent }}
            >
              {monogram}
            </div>
            <div>
              <p className="text-[15px] font-bold">{organizationName}</p>
              <p className="text-[9.5px] text-slate-400">{verifiedDomain || brandConfig.brandName}</p>
            </div>
          </div>
          <span
            className="rounded border px-2.5 py-1 text-[8px] font-bold tracking-[0.08em]"
            style={{ borderColor: accent, color: accent, backgroundColor: '#102924' }}
          >
            ● {formatTrustUpper(trustTier)}
          </span>
        </div>
        <div className="h-1.5 w-full" style={{ backgroundColor: accent }} />
        <div className="flex flex-1 flex-col justify-between p-10">
          <div className="space-y-4">
            <div className="flex items-center justify-between border-b border-slate-200 pb-3 text-[9px] font-bold tracking-[0.12em]">
              <span style={{ color: accent }}>VERIFIED {formatCategoryUpper(category)}</span>
              <span className="text-slate-400">ISSUED {issuedDateLabel.toUpperCase()}</span>
            </div>
            <div className="pt-4">
              <p className="text-[9.5px] font-bold tracking-[0.14em] text-slate-400 uppercase">AWARDED TO</p>
              <h2 className="mt-1 text-[34px] font-bold tracking-tight text-slate-900">{recipientName}</h2>
              <h3 className="mt-2 text-[19px] font-bold text-slate-800">{title}</h3>
              {bilingual && secondaryTitle.trim() && (
                <p className="mt-1 text-[12px] italic text-slate-500">{secondaryTitle}</p>
              )}
            </div>
            <div className="grid grid-cols-3 gap-4 border-y border-slate-200 py-4">
              {metrics.slice(0, 3).map((m) => (
                <div key={m.label}>
                  <p className="text-[8px] font-bold tracking-[0.1em] text-slate-400 uppercase">{m.label}</p>
                  <p className="mt-1 text-[12px] font-bold text-slate-900">{m.value}</p>
                </div>
              ))}
            </div>
          </div>

          <div className="flex items-end justify-between">
            <SignerView
              name={primarySignerName || 'Authorized Director'}
              role={primarySignerTitle || organizationName}
              ink="#0F172A"
              rule="#CBD5E1"
              isDark={false}
            />
            <div className="flex items-center gap-2.5">
              <div className="text-right">
                <p className="font-mono text-[9.5px] font-bold text-slate-900">{documentCode}</p>
                <p className="text-[8px] text-slate-400">Ed25519 • Verified</p>
              </div>
              <div className="rounded border border-slate-200 p-1">
                <VectorQrGraphic size={48} />
              </div>
            </div>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className="relative flex h-full w-full bg-white text-slate-900">
      {/* Left Obsidian Spine */}
      <div className="relative flex w-[218px] shrink-0 flex-col justify-between bg-[#0B1220] p-6 text-white">
        <div className="space-y-4">
          <div
            className="flex h-11 w-11 items-center justify-center rounded text-[14px] font-bold text-[#0B1220]"
            style={{ backgroundColor: accent }}
          >
            {monogram}
          </div>
          <div>
            <p className="text-[14px] font-bold leading-snug">{organizationName}</p>
            {verifiedDomain && <p className="mt-0.5 text-[9.5px] text-slate-400">{verifiedDomain}</p>}
          </div>
          <div
            className="inline-block rounded border px-2.5 py-1 text-[7.5px] font-bold tracking-[0.08em]"
            style={{ borderColor: accent, color: accent, backgroundColor: '#102924' }}
          >
            ● {formatTrustUpper(trustTier)}
          </div>
          <div className="h-px bg-slate-800" />
          <div>
            <p className="text-[7px] font-bold tracking-[0.1em] text-slate-500 uppercase">CREDENTIAL ID</p>
            <p className="mt-0.5 font-mono text-[10.5px] font-bold">{documentCode}</p>
          </div>
          <div>
            <p className="text-[7px] font-bold tracking-[0.1em] text-slate-500 uppercase">CRYPTOGRAPHY</p>
            <p className="mt-0.5 text-[9.5px] font-bold" style={{ color: accent }}>
              Ed25519 + HMAC-SHA256
            </p>
            <p className="text-[8px] text-slate-400">W3C Verifiable Credential</p>
          </div>
        </div>

        <div className="flex items-center gap-2.5 rounded border border-slate-800 bg-[#111A2E] p-2.5">
          <div className="shrink-0 rounded bg-white p-1">
            <VectorQrGraphic size={46} />
          </div>
          <div>
            <p className="text-[8.5px] font-bold text-white">LIVE VERIFY</p>
            <p className="text-[7.5px] leading-tight text-slate-400">Scan QR to audit signature live</p>
            <p className="mt-0.5 text-[7px] font-semibold" style={{ color: accent }}>
              {brandConfig.brandName}
            </p>
          </div>
        </div>
      </div>

      {/* Accent Strip */}
      <div className="w-[4px] shrink-0" style={{ backgroundColor: accent }} />

      {/* Right Crisp Swiss Canvas */}
      <div className="relative flex flex-1 flex-col justify-between px-10 py-8">
        <div className="absolute inset-x-0 top-0 h-[5px]" style={{ backgroundColor: accent, opacity: 0.85 }} />
        <svg viewBox={`0 0 ${w - 222} ${h}`} className="pointer-events-none absolute inset-0 h-full w-full">
          <circle cx={w - 270} cy="74" r="96" fill="none" stroke="#E2E8F0" strokeWidth="0.9" opacity="0.7" />
        </svg>

        <div className="relative flex items-center justify-between border-b border-slate-200 pb-3">
          <span className="text-[9.5px] font-bold tracking-[0.14em]" style={{ color: accent }}>
            VERIFIED {formatCategoryUpper(category)}
          </span>
          <span className="text-[8.5px] font-semibold tracking-[0.08em] text-slate-500">
            ISSUED {issuedDateLabel.toUpperCase()}
          </span>
        </div>

        <div className="relative my-auto space-y-3 py-4">
          <p className="text-[9px] font-bold tracking-[0.14em] text-slate-400 uppercase">AWARDED TO</p>
          <h2 className="text-[35px] font-bold tracking-tight text-slate-900">{recipientName}</h2>
          <h3 className="text-[19px] font-bold text-slate-800">{title}</h3>
          {bilingual && secondaryTitle.trim() && (
            <p className="text-[12.5px] italic text-slate-500">{secondaryTitle}</p>
          )}
          <div className="mt-5 grid grid-cols-3 gap-5 border-y border-slate-200 py-3.5">
            {metrics.slice(0, 3).map((m) => (
              <div key={m.label}>
                <p className="text-[7.5px] font-bold tracking-[0.1em] text-slate-400 uppercase">{m.label}</p>
                <p className="mt-1 text-[12px] font-bold text-slate-900">{m.value}</p>
              </div>
            ))}
          </div>
        </div>

        <div className="relative flex items-end justify-between">
          <div className="flex items-end gap-8">
            <SignerView
              name={primarySignerName || 'Authorized Director'}
              role={primarySignerTitle || organizationName}
              ink="#0F172A"
              rule="#CBD5E1"
              isDark={false}
            />
            {secondarySignerName && (
              <SignerView
                name={secondarySignerName}
                role={secondarySignerTitle || ''}
                ink="#0F172A"
                rule="#CBD5E1"
                isDark={false}
              />
            )}
          </div>
          <div className="text-right">
            <p className="text-[7.5px] font-bold tracking-[0.1em] text-slate-500 uppercase">
              SEALED BY {brandConfig.brandName.toUpperCase()}
            </p>
            <p className="font-mono text-[7.5px] text-slate-400">Ed25519 • SHA-256</p>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   3 & 9: SOVEREIGN OBSIDIAN PLATINUM + MIDNIGHT CYBER SAPPHIRE
   ============================================================================ */
function DarkLuxuryCanvas({
  w,
  h,
  isLandscape,
  isCyber,
  accent,
  monogram,
  category,
  organizationName,
  verifiedDomain,
  trustTier,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  metrics,
  primarySignerName,
  primarySignerTitle,
  secondarySignerName,
  secondarySignerTitle,
}: {
  w: number
  h: number
  isLandscape: boolean
  isCyber: boolean
  accent: string
  monogram: string
  category: DocumentCategory
  organizationName: string
  verifiedDomain: string | null
  trustTier: TrustTier
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
  secondarySignerName: string | null
  secondarySignerTitle: string | null
}) {
  const bg = isCyber ? '#070B14' : '#090D16'
  const cardBg = isCyber ? '#0D1526' : '#111827'
  const cardBorder = isCyber ? '#1E3A5F' : '#273145'

  return (
    <div className="relative h-full w-full text-white" style={{ backgroundColor: bg }}>
      <svg viewBox={`0 0 ${w} ${h}`} className="pointer-events-none absolute inset-0 h-full w-full">
        <circle cx={w - 130} cy="110" r="190" fill={accent} opacity="0.07" />
        <circle cx="110" cy={h - 90} r="160" fill={accent} opacity="0.045" />
        <rect x="20" y="20" width={w - 40} height={h - 40} fill="none" stroke={accent} strokeWidth="1.2" opacity="0.85" />
        <rect x="26" y="26" width={w - 52} height={h - 52} fill="none" stroke="#334155" strokeWidth="0.6" />
        {isCyber ? (
          <>
            <path d="M 20 72 L 20 20 L 72 20" fill="none" stroke={accent} strokeWidth="2.5" />
            <path d={`M ${w - 72} 20 L ${w - 20} 20 L ${w - 20} 72`} fill="none" stroke={accent} strokeWidth="2.5" />
            <path d={`M 20 ${h - 72} L 20 ${h - 20} L 72 ${h - 20}`} fill="none" stroke={accent} strokeWidth="2.5" />
            <path d={`M ${w - 72} ${h - 20} L ${w - 20} ${h - 20} L ${w - 20} ${h - 72}`} fill="none" stroke={accent} strokeWidth="2.5" />
            <path d={`M ${w - 180} 26 L ${w - 150} 52 L ${w - 46} 52`} fill="none" stroke={accent} strokeWidth="0.9" opacity="0.5" />
            <circle cx={w - 180} cy="26" r="2.5" fill={accent} />
            <circle cx={w - 46} cy="52" r="2.5" fill={accent} />
          </>
        ) : (
          <>
            <polygon points="20,20 34,20 20,34" fill={accent} opacity="0.85" />
            <polygon points={`${w - 20},20 ${w - 34},20 ${w - 20},34`} fill={accent} opacity="0.85" />
            <polygon points={`20,${h - 20} 34,${h - 20} 20,${h - 34}`} fill={accent} opacity="0.85" />
            <polygon points={`${w - 20},${h - 20} ${w - 34},${h - 20} ${w - 20},${h - 34}`} fill={accent} opacity="0.85" />
          </>
        )}
      </svg>

      <div
        className="relative flex h-full flex-col justify-between"
        style={{ padding: isLandscape ? '40px 52px' : '50px 40px' }}
      >
        <div className="flex items-center justify-between gap-4">
          <div className="flex items-center gap-3.5">
            <div
              className="flex h-10 w-10 items-center justify-center rounded text-[13px] font-bold text-[#090D16]"
              style={{ backgroundColor: accent }}
            >
              {monogram}
            </div>
            <div>
              <p className="text-[13px] font-bold tracking-[0.06em] uppercase">{organizationName}</p>
              <p className="text-[9px] text-slate-400">
                {verifiedDomain || brandConfig.brandName} • {formatTrustUpper(trustTier)}
              </p>
            </div>
          </div>

          <span
            className="rounded-full border px-3.5 py-1 text-[8px] font-bold tracking-[0.12em] uppercase"
            style={{ backgroundColor: cardBg, borderColor: accent, color: accent }}
          >
            {isCyber ? `// ${formatCategoryUpper(category)}` : `★ ${formatCategoryUpper(category)}`}
          </span>
        </div>

        <div className="space-y-3">
          <p className="text-[9px] font-bold tracking-[0.2em] uppercase" style={{ color: accent }}>
            {isCyber
              ? 'CRYPTOGRAPHICALLY VERIFIED // ED25519 + HMAC-SHA256'
              : 'CRYPTOGRAPHICALLY SEALED CREDENTIAL'}
          </p>
          <h2 className="font-bold tracking-tight" style={{ fontSize: isLandscape ? '38px' : '32px', lineHeight: 1.1 }}>
            {recipientName}
          </h2>
          <h3 className="font-semibold text-slate-200" style={{ fontSize: isLandscape ? '19px' : '17px' }}>
            {title}
          </h3>
          {bilingual && secondaryTitle.trim() && (
            <p className="text-[12px] italic text-slate-400">{secondaryTitle}</p>
          )}
          <p className="max-w-[580px] text-[10.5px] leading-relaxed text-slate-400">
            Verified credential backed by deterministic canonical hashing, asymmetric Ed25519 signing, and live revocation status proof.
          </p>

          <div className={`grid gap-3 pt-2 ${isLandscape ? 'grid-cols-4' : 'grid-cols-3'}`}>
            {metrics.slice(0, isLandscape ? 3 : 2).map((m) => (
              <div
                key={m.label}
                className="rounded border px-3.5 py-2.5"
                style={{ backgroundColor: cardBg, borderColor: cardBorder }}
              >
                <p className="text-[7px] font-bold tracking-[0.1em] text-slate-400 uppercase">{m.label}</p>
                <p className="mt-1 truncate text-[11.5px] font-bold text-white">{m.value}</p>
              </div>
            ))}
            <div className="rounded border border-emerald-500/70 bg-[#092420] px-3.5 py-2.5">
              <p className="text-[7px] font-bold tracking-[0.1em] text-emerald-300 uppercase">SIGNATURE PROOF</p>
              <p className="mt-1 text-[11.5px] font-bold text-emerald-400">Ed25519 VALID</p>
            </div>
          </div>
        </div>

        <div className="flex items-end justify-between gap-4">
          <div className="flex items-end gap-8">
            <SignerView
              name={primarySignerName || 'Authorized Director'}
              role={primarySignerTitle || organizationName}
              ink="#FFFFFF"
              rule={accent}
              isDark
            />
            {secondarySignerName && isLandscape && (
              <SignerView
                name={secondarySignerName}
                role={secondarySignerTitle || ''}
                ink="#FFFFFF"
                rule={accent}
                isDark
              />
            )}
          </div>

          <div
            className="flex items-center gap-3 rounded border px-3 py-2.5"
            style={{ backgroundColor: cardBg, borderColor: cardBorder }}
          >
            <div className="text-right">
              <p className="text-[7.5px] font-bold tracking-[0.1em] uppercase" style={{ color: accent }}>
                LIVE VERIFICATION
              </p>
              <p className="font-mono text-[10px] font-bold text-white">{documentCode}</p>
              <p className="text-[7px] text-slate-400">JWKS • W3C VC 2.0</p>
            </div>
            <div className="rounded bg-white p-1">
              <VectorQrGraphic size={48} />
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   4: OFFICIAL SECURITY GUILLOCHÉ
   ============================================================================ */
function OfficialGuillocheCanvas({
  w,
  isLandscape,
  navy,
  monogram,
  category,
  organizationName,
  verifiedDomain,
  trustTier,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  issuedDateLabel,
  expiresDateLabel,
  metrics,
  primarySignerName,
  primarySignerTitle,
  secondarySignerName,
  secondarySignerTitle,
}: {
  w: number
  isLandscape: boolean
  navy: string
  monogram: string
  category: DocumentCategory
  organizationName: string
  verifiedDomain: string | null
  trustTier: TrustTier
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  issuedDateLabel: string
  expiresDateLabel: string | null
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
  secondarySignerName: string | null
  secondarySignerTitle: string | null
}) {
  const headerH = isLandscape ? 88 : 98

  return (
    <div className="relative h-full w-full bg-white p-[20px] text-slate-900">
      <div className="relative flex h-full w-full flex-col border-[1.5px]" style={{ borderColor: navy }}>
        {/* Guilloché wave top band */}
        <div
          className="relative flex items-center justify-between overflow-hidden px-6 text-white"
          style={{ height: `${headerH}px`, backgroundColor: navy }}
        >
          <svg
            viewBox={`0 0 ${w - 40} ${headerH}`}
            className="pointer-events-none absolute inset-0 h-full w-full"
            preserveAspectRatio="none"
          >
            {[0, 1, 2, 3, 4, 5].map((i) => {
              const y = 14 + i * 11
              const amp = 10 + (i % 3) * 4
              return (
                <path
                  key={i}
                  d={`M 0 ${y} Q ${(w - 40) / 4} ${y - amp} ${(w - 40) / 2} ${y} T ${w - 40} ${y}`}
                  fill="none"
                  stroke="#FFFFFF"
                  strokeWidth="0.8"
                  opacity="0.18"
                />
              )
            })}
          </svg>

          <div className="relative flex items-center gap-3.5">
            <div
              className="flex h-11 w-11 items-center justify-center rounded bg-white text-[14px] font-bold"
              style={{ color: navy }}
            >
              {monogram}
            </div>
            <div>
              <p className="text-[15px] font-bold tracking-[0.04em] uppercase">{organizationName}</p>
              <p className="text-[9px] text-slate-300">{verifiedDomain || 'Official Institutional Record'}</p>
            </div>
          </div>

          <div className="relative text-right">
            <span className="inline-block rounded bg-white px-3 py-1 font-mono text-[10.5px] font-bold" style={{ color: navy }}>
              {documentCode}
            </span>
            <p className="mt-1 text-[7px] font-bold tracking-[0.1em] text-slate-300 uppercase">
              OFFICIAL AUTHORIZATION RECORD
            </p>
          </div>
        </div>
        <div className="h-[3px] w-full bg-[#C6A15B]" />

        <div className="flex flex-1 flex-col justify-between px-7 py-6">
          <div className="space-y-4">
            <div className="flex items-start justify-between gap-4">
              <div>
                <p className="text-[9px] font-bold tracking-[0.12em] uppercase" style={{ color: navy }}>
                  {formatCategoryUpper(category)}
                </p>
                <h3 className="mt-0.5 text-[21px] font-bold text-slate-900">{title}</h3>
                {bilingual && secondaryTitle.trim() && (
                  <p className="text-[12px] italic text-slate-500">{secondaryTitle}</p>
                )}
              </div>
              <span className="shrink-0 rounded border border-emerald-500 bg-emerald-50 px-3 py-1 text-[8px] font-bold text-emerald-700">
                {formatTrustUpper(trustTier)}
              </span>
            </div>

            <div className="flex overflow-hidden rounded border border-slate-300 bg-slate-50">
              <div className="w-1.5 shrink-0" style={{ backgroundColor: navy }} />
              <div className="px-4 py-3.5">
                <p className="text-[8px] font-bold tracking-[0.1em] text-slate-500 uppercase">
                  AUTHORIZED ENTITY / RECIPIENT
                </p>
                <p className="mt-0.5 text-[22px] font-bold text-slate-900">{recipientName}</p>
                <p className="mt-0.5 text-[9.5px] text-slate-600">
                  Issued: {issuedDateLabel}
                  {expiresDateLabel ? ` • Valid Until: ${expiresDateLabel}` : ''}
                </p>
              </div>
            </div>

            <div className="grid grid-cols-4 divide-x divide-slate-200 rounded border border-slate-200">
              {metrics.slice(0, 4).map((m) => (
                <div key={m.label} className="px-3.5 py-2.5">
                  <p className="text-[7px] font-bold tracking-[0.08em] text-slate-400 uppercase">{m.label}</p>
                  <p className="mt-1 truncate text-[10.5px] font-bold text-slate-900">{m.value}</p>
                </div>
              ))}
            </div>
          </div>

          <div className="flex items-end justify-between border-t border-slate-200 pt-4">
            <div className="flex items-end gap-8">
              <SignerView
                name={primarySignerName || 'Authorized Director'}
                role={primarySignerTitle || organizationName}
                ink="#0F172A"
                rule="#94A3B8"
                isDark={false}
              />
              {secondarySignerName && isLandscape && (
                <SignerView
                  name={secondarySignerName}
                  role={secondarySignerTitle || ''}
                  ink="#0F172A"
                  rule="#94A3B8"
                  isDark={false}
                />
              )}
            </div>

            <div className="flex items-center gap-2.5">
              <div className="text-right">
                <p className="text-[7.5px] font-bold tracking-[0.08em] uppercase" style={{ color: navy }}>
                  SCAN TO VERIFY LIVE
                </p>
                <p className="font-mono text-[9.5px] font-bold text-slate-900">{documentCode}</p>
                <p className="text-[7px] text-slate-400">Ed25519 • {brandConfig.brandName}</p>
              </div>
              <div className="rounded border border-slate-300 bg-white p-1">
                <VectorQrGraphic size={48} />
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   5: EXECUTIVE COMPLIANCE LETTERHEAD (HR / OHS)
   ============================================================================ */
function ExecutiveLetterheadCanvas({
  w,
  h,
  isLandscape,
  accent,
  monogram,
  category,
  organizationName,
  verifiedDomain,
  trustTier,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  issuedDateLabel,
  expiresDateLabel,
  metrics,
  primarySignerName,
  primarySignerTitle,
}: {
  w: number
  h: number
  isLandscape: boolean
  accent: string
  monogram: string
  category: DocumentCategory
  organizationName: string
  verifiedDomain: string | null
  trustTier: TrustTier
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  issuedDateLabel: string
  expiresDateLabel: string | null
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
}) {
  const rows: Array<{ label: string; value: string }> = [
    { label: 'Recipient / Belge Sahibi', value: recipientName },
    { label: 'Category / Kategori', value: formatCategoryUpper(category) },
    { label: 'Issued Date (UTC)', value: issuedDateLabel },
    ...(expiresDateLabel ? [{ label: 'Valid Until (UTC)', value: expiresDateLabel }] : []),
    ...metrics.slice(0, isLandscape ? 2 : 3),
  ]

  return (
    <div className="relative h-full w-full bg-white text-slate-900">
      <div className="h-[10px] w-full" style={{ backgroundColor: accent }} />
      <div className="h-[2.5px] w-full bg-[#C6A15B]" />
      <svg viewBox={`0 0 ${w} ${h}`} className="pointer-events-none absolute inset-0 h-full w-full">
        <rect x="18" y="22" width={w - 36} height={h - 40} fill="none" stroke="#CBD5E1" strokeWidth="0.9" />
        <circle cx={w - 76} cy={h - 140} r="110" fill="none" stroke={accent} strokeWidth="0.9" opacity="0.06" />
      </svg>

      <div
        className="relative flex h-[calc(100%-13px)] flex-col justify-between"
        style={{ padding: isLandscape ? '26px 42px' : '34px 38px' }}
      >
        <div className="space-y-4">
          <div className="flex items-center justify-between border-b-2 pb-4" style={{ borderColor: accent }}>
            <div className="flex items-center gap-3.5">
              <div
                className="flex h-11 w-11 items-center justify-center rounded text-[14px] font-bold text-white"
                style={{ backgroundColor: accent }}
              >
                {monogram}
              </div>
              <div>
                <p className="text-[15.5px] font-bold" style={{ color: accent }}>
                  {organizationName}
                </p>
                <p className="text-[9px] text-slate-500">{verifiedDomain || brandConfig.brandName}</p>
              </div>
            </div>

            <div className="text-right">
              <span className="inline-block rounded border border-blue-600 bg-blue-50 px-2.5 py-0.5 text-[7.5px] font-bold text-blue-700">
                {formatTrustUpper(trustTier)}
              </span>
              <p className="mt-1 font-mono text-[9px] font-bold text-slate-800">REF: {documentCode}</p>
            </div>
          </div>

          <div>
            <p className="text-[8.5px] font-bold tracking-[0.12em] uppercase" style={{ color: accent }}>
              {formatCategoryUpper(category)}
            </p>
            <h3 className="mt-0.5 text-[20px] font-bold text-slate-900">{title}</h3>
            {bilingual && secondaryTitle.trim() && (
              <p className="text-[11.5px] italic text-slate-500">{secondaryTitle}</p>
            )}
          </div>

          <div
            className="border-l-[3.5px] bg-slate-50 px-4 py-3 text-[10.5px] leading-relaxed text-slate-700"
            style={{ borderColor: accent }}
          >
            This official compliance record certifies that <strong>{recipientName}</strong> has fulfilled all
            mandatory requirements associated with &ldquo;{title}&rdquo; as attested by {organizationName}.
          </div>

          <div className="overflow-hidden rounded border border-slate-300">
            {rows.map((row, idx) => (
              <div
                key={row.label}
                className={`grid grid-cols-3 border-b border-slate-200 px-3.5 py-2 text-[10px] last:border-b-0 ${
                  idx % 2 === 1 ? 'bg-slate-50' : 'bg-white'
                }`}
              >
                <span className="font-bold text-slate-500">{row.label}</span>
                <span className="col-span-2 font-semibold text-slate-900">{row.value}</span>
              </div>
            ))}
          </div>
        </div>

        <div className="flex items-end justify-between border-t border-slate-300 pt-4">
          <SignerView
            name={primarySignerName || 'Authorized Director'}
            role={primarySignerTitle || organizationName}
            ink="#0F172A"
            rule="#94A3B8"
            isDark={false}
          />
          <div className="flex items-center gap-2.5">
            <div className="text-right">
              <p className="text-[7.5px] font-bold tracking-[0.08em] uppercase" style={{ color: accent }}>
                SCAN TO VERIFY LIVE
              </p>
              <p className="font-mono text-[9px] font-bold">{documentCode}</p>
            </div>
            <div className="rounded border border-slate-300 p-1">
              <VectorQrGraphic size={48} />
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   8: ARCTIC CALIBRATION (ISO / METROLOGY)
   ============================================================================ */
function ArcticCalibrationCanvas({
  w,
  isLandscape,
  steel,
  monogram,
  organizationName,
  verifiedDomain,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  issuedDateLabel,
  expiresDateLabel,
  metrics,
  primarySignerName,
  primarySignerTitle,
}: {
  w: number
  isLandscape: boolean
  steel: string
  monogram: string
  organizationName: string
  verifiedDomain: string | null
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  issuedDateLabel: string
  expiresDateLabel: string | null
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
}) {
  const headerH = isLandscape ? 80 : 90
  const rows: Array<{ label: string; value: string }> = [
    { label: 'Certificate Code', value: documentCode },
    { label: 'Calibration Date', value: issuedDateLabel },
    { label: 'Cryptographic Proof', value: 'Ed25519 + HMAC-SHA256' },
    ...metrics.slice(0, isLandscape ? 2 : 3),
  ]

  return (
    <div className="relative h-full w-full bg-white p-[20px] text-slate-900">
      <div className="flex h-full w-full flex-col border-[1.2px]" style={{ borderColor: steel }}>
        <div
          className="relative flex items-center justify-between overflow-hidden px-6 text-white"
          style={{ height: `${headerH}px`, backgroundColor: steel }}
        >
          <svg
            viewBox={`0 0 ${w - 40} ${headerH}`}
            className="pointer-events-none absolute inset-0 h-full w-full"
          >
            {Array.from({ length: 28 }).map((_, i) => (
              <line
                key={`v-${i}`}
                x1={i * 30}
                y1="0"
                x2={i * 30}
                y2={headerH}
                stroke="#38BDF8"
                strokeWidth="0.45"
                opacity="0.25"
              />
            ))}
            {[20, 40, 60, 80].map((y) => (
              <line
                key={`h-${y}`}
                x1="0"
                y1={y}
                x2={w - 40}
                y2={y}
                stroke="#38BDF8"
                strokeWidth="0.45"
                opacity="0.25"
              />
            ))}
          </svg>
          <div className="relative flex items-center gap-3">
            <div
              className="flex h-10 w-10 items-center justify-center rounded bg-[#38BDF8] text-[13px] font-bold"
              style={{ color: steel }}
            >
              {monogram}
            </div>
            <div>
              <p className="text-[7.5px] font-bold tracking-[0.14em] text-sky-300 uppercase">
                CALIBRATION & TECHNICAL INSPECTION CERTIFICATE
              </p>
              <p className="text-[14.5px] font-bold">{organizationName}</p>
              <p className="text-[8.5px] text-sky-200">{verifiedDomain || brandConfig.brandName}</p>
            </div>
          </div>
          <div className="relative text-right">
            <span className="inline-block rounded border border-sky-400 bg-[#082F49] px-2.5 py-1 font-mono text-[9.5px] font-bold text-sky-100">
              {documentCode}
            </span>
            <p className="mt-1 text-[7.5px] text-sky-200">ISO TRACEABLE • {issuedDateLabel}</p>
          </div>
        </div>
        <div className="h-[3px] w-full bg-[#0284C7]" />

        <div className="flex flex-1 flex-col justify-between px-7 py-5">
          <div className="space-y-4">
            <div className="flex items-start justify-between gap-3">
              <div>
                <h3 className="text-[19px] font-bold text-slate-900">{title}</h3>
                {bilingual && secondaryTitle.trim() && (
                  <p className="text-[11px] italic text-slate-500">{secondaryTitle}</p>
                )}
              </div>
              <span className="shrink-0 rounded border border-sky-600 bg-sky-50 px-2.5 py-1 text-[7.5px] font-bold text-sky-700">
                CONFORMANCE PASSED
              </span>
            </div>

            <div className="flex items-center justify-between rounded border border-sky-200 bg-sky-50/70 px-4 py-3">
              <div>
                <p className="text-[7.5px] font-bold tracking-[0.1em] text-sky-700 uppercase">
                  CLIENT / ASSET OWNER
                </p>
                <p className="mt-0.5 text-[16px] font-bold text-slate-900">{recipientName}</p>
              </div>
              <div className="text-right">
                <p className="text-[7.5px] font-bold tracking-[0.1em] text-sky-700 uppercase">
                  NEXT CALIBRATION DUE
                </p>
                <p className="mt-0.5 text-[13px] font-bold" style={{ color: steel }}>
                  {expiresDateLabel || '16 Dec 2027'}
                </p>
              </div>
            </div>

            <div className="overflow-hidden rounded border border-slate-300">
              {rows.map((row, idx) => (
                <div
                  key={row.label}
                  className={`grid grid-cols-3 border-b border-slate-200 px-3.5 py-2 text-[10px] last:border-b-0 ${
                    idx % 2 === 1 ? 'bg-slate-50' : 'bg-white'
                  }`}
                >
                  <span className="text-[8.5px] font-bold tracking-wider text-slate-500 uppercase">
                    {row.label}
                  </span>
                  <span className="col-span-2 font-semibold text-slate-900">{row.value}</span>
                </div>
              ))}
            </div>
          </div>

          <div className="flex items-end justify-between border-t border-slate-300 pt-4">
            <SignerView
              name={primarySignerName || 'Chief Metrology Engineer'}
              role={primarySignerTitle || organizationName}
              ink="#0F172A"
              rule="#94A3B8"
              isDark={false}
            />
            <div className="flex items-center gap-2.5">
              <div className="text-right">
                <p className="text-[7.5px] font-bold tracking-[0.08em] uppercase" style={{ color: steel }}>
                  SCAN TO VERIFY LIVE
                </p>
                <p className="font-mono text-[9px] font-bold">{documentCode}</p>
              </div>
              <div className="rounded border border-slate-300 p-1">
                <VectorQrGraphic size={48} />
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

/* ============================================================================
   10: MINIMAL IVORY ATELIER
   ============================================================================ */
function MinimalAtelierCanvas({
  w,
  h,
  isLandscape,
  ink,
  category,
  organizationName,
  verifiedDomain,
  title,
  recipientName,
  bilingual,
  secondaryTitle,
  documentCode,
  metrics,
  primarySignerName,
  primarySignerTitle,
}: {
  w: number
  h: number
  isLandscape: boolean
  ink: string
  category: DocumentCategory
  organizationName: string
  verifiedDomain: string | null
  title: string
  recipientName: string
  bilingual: boolean
  secondaryTitle: string
  documentCode: string
  metrics: ReadonlyArray<{ label: string; value: string }>
  primarySignerName: string | null
  primarySignerTitle: string | null
}) {
  return (
    <div className="relative h-full w-full bg-[#FAF8F5]" style={{ color: ink }}>
      <svg viewBox={`0 0 ${w} ${h}`} className="pointer-events-none absolute inset-0 h-full w-full">
        <rect x="24" y="24" width={w - 48} height={h - 48} fill="none" stroke={ink} strokeWidth="0.9" opacity="0.85" />
        <line x1="16" y1="24" x2="24" y2="24" stroke={ink} strokeWidth="0.9" />
        <line x1="24" y1="16" x2="24" y2="24" stroke={ink} strokeWidth="0.9" />
        <line x1={w - 24} y1="24" x2={w - 16} y2="24" stroke={ink} strokeWidth="0.9" />
        <line x1={w - 24} y1="16" x2={w - 24} y2="24" stroke={ink} strokeWidth="0.9" />
        <line x1="16" y1={h - 24} x2="24" y2={h - 24} stroke={ink} strokeWidth="0.9" />
        <line x1="24" y1={h - 24} x2="24" y2={h - 16} stroke={ink} strokeWidth="0.9" />
        <line x1={w - 24} y1={h - 24} x2={w - 16} y2={h - 24} stroke={ink} strokeWidth="0.9" />
        <line x1={w - 24} y1={h - 24} x2={w - 24} y2={h - 16} stroke={ink} strokeWidth="0.9" />
      </svg>

      <div
        className="relative flex h-full flex-col justify-between"
        style={{ padding: isLandscape ? '46px 58px' : '58px 48px' }}
      >
        <div className="flex items-start justify-between border-b border-zinc-300 pb-4">
          <div>
            <p className="text-[11px] font-bold tracking-[0.2em] uppercase">{organizationName}</p>
            {verifiedDomain && <p className="mt-0.5 text-[8.5px] text-zinc-500">{verifiedDomain}</p>}
          </div>
          <p className="font-mono text-[9px] font-semibold tracking-[0.1em] text-zinc-600">{documentCode}</p>
        </div>

        <div className="my-auto space-y-4 py-6">
          <p className="text-[8.5px] font-bold tracking-[0.24em] text-zinc-500 uppercase">
            {formatCategoryUpper(category)}
          </p>
          <h2
            className="font-bold tracking-tight"
            style={{
              fontFamily: "Georgia, 'Times New Roman', serif",
              fontSize: isLandscape ? '40px' : '38px',
              lineHeight: 1.1,
            }}
          >
            {recipientName}
          </h2>
          <div className="h-[1.5px] w-14" style={{ backgroundColor: ink }} />
          <h3
            className="text-[20px] text-zinc-800"
            style={{ fontFamily: "Georgia, 'Times New Roman', serif" }}
          >
            {title}
          </h3>
          {bilingual && secondaryTitle.trim() && (
            <p
              className="text-[13px] italic text-zinc-500"
              style={{ fontFamily: "Georgia, 'Times New Roman', serif" }}
            >
              {secondaryTitle}
            </p>
          )}
          <div className="flex flex-wrap gap-8 pt-4">
            {metrics.slice(0, 3).map((m) => (
              <div key={m.label}>
                <p className="text-[7px] font-bold tracking-[0.16em] text-zinc-500 uppercase">{m.label}</p>
                <p className="mt-1 text-[11px] font-semibold">{m.value}</p>
              </div>
            ))}
          </div>
        </div>

        <div className="flex items-end justify-between border-t border-zinc-300 pt-4">
          <SignerView
            name={primarySignerName || 'Authorized Director'}
            role={primarySignerTitle || organizationName}
            ink={ink}
            rule="#A1A1AA"
            isDark={false}
          />

          <ScallopedSealSvg primary={ink} core="#FAF8F5" size={48} />

          <div className="flex items-center gap-2.5">
            <div className="text-right">
              <p className="text-[7px] font-bold tracking-[0.14em] text-zinc-600 uppercase">VERIFY LIVE</p>
              <p className="text-[7px] text-zinc-400">{brandConfig.brandName}</p>
            </div>
            <div className="border border-zinc-300 bg-white p-1">
              <VectorQrGraphic size={46} />
            </div>
          </div>
        </div>
      </div>
    </div>
  )
}

function SignerView({
  name,
  role,
  ink,
  rule,
  isDark,
}: {
  name: string
  role: string
  ink: string
  rule: string
  isDark: boolean
}) {
  return (
    <div className="min-w-[130px]">
      <p
        className="mb-1 text-[15px] italic"
        style={{
          fontFamily: "Georgia, 'Times New Roman', serif",
          color: isDark ? '#E5C77B' : '#475569',
        }}
      >
        {name}
      </p>
      <div className="mb-1.5 h-[0.75px] w-full" style={{ backgroundColor: rule }} />
      <p className="text-[9.5px] font-bold" style={{ color: ink }}>
        {name}
      </p>
      {role && (
        <p className="text-[8px]" style={{ color: isDark ? '#94A3B8' : '#64748B' }}>
          {role}
        </p>
      )}
    </div>
  )
}
