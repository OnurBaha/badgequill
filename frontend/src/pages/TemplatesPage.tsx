import { useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import {
  AlertTriangle,
  ArrowUpRight,
  Eye,
  FileText,
  LayoutTemplate,
  Loader2,
  Moon,
  Plus,
  Sparkles,
  Sun,
  Trash2,
  Upload,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { brandConfig } from '@/config/brand'
import {
  PRESET_MAP,
  TEMPLATE_PRESETS,
  parsePresetLayout,
  type PresetFinish,
  type PresetThemeId,
  type TemplatePresetDefinition,
} from '@/config/templatePresets'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiDownloadBlob, apiRequest, openBlobInNewTab } from '@/lib/api'
import { formatDate, parseJsonSafe } from '@/lib/utils'
import { TemplatePreviewCard } from '@/components/templates/TemplatePreviewCard'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import { Skeleton } from '@/components/ui/skeleton'
import type {
  DocumentCategory,
  SignerDto,
  TemplateBaseStyle,
  TemplateDetailDto,
  TemplateOrientation,
  TemplateSchemaField,
  TemplateSummaryDto,
} from '@/types/api'

const CATEGORIES: DocumentCategory[] = ['Certificate', 'HrDocument', 'Authorization', 'WarrantyService']
const ORIENTATIONS: TemplateOrientation[] = ['Landscape', 'Portrait']
const STYLES: TemplateBaseStyle[] = [
  'ModernMinimal',
  'ClassicAcademic',
  'CorporateAuth',
  'HrLetterhead',
  'CustomUpload',
]

interface SignerSnapshotParsed {
  fullName?: string
  title?: string
}

export function TemplatesPage() {
  const { user } = useAuth()
  const { t, locale } = useI18n()
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const [categoryFilter, setCategoryFilter] = useState<string>('')
  const [finishFilter, setFinishFilter] = useState<'all' | PresetFinish>('all')
  const [createOpen, setCreateOpen] = useState(false)
  const [selectedPresetForCreate, setSelectedPresetForCreate] = useState<PresetThemeId>('royal-prestige')
  const [selectedAccentForCreate, setSelectedAccentForCreate] = useState<string>('#C6A15B')
  const [selectedSchemaForCreate, setSelectedSchemaForCreate] = useState<readonly TemplateSchemaField[]>([])
  const [previewPreset, setPreviewPreset] = useState<TemplatePresetDefinition | null>(null)
  const [previewOrientation, setPreviewOrientation] = useState<TemplateOrientation>('Landscape')
  const [pdfPreviewingId, setPdfPreviewingId] = useState<string | null>(null)

  const canManage = user?.role === 'OrgAdmin' || user?.role === 'Approver'
  const orgName = user?.organization?.name || brandConfig.brandName
  const orgDomain = user?.organization?.websiteDomain ?? null
  const orgTrustTier = user?.organization?.trustTier ?? 'OfficiallyVerified'

  const queryPath = categoryFilter ? `/api/templates?category=${categoryFilter}` : '/api/templates'

  const { data: templates, isLoading, isError, refetch } = useQuery({
    queryKey: ['templates', categoryFilter],
    queryFn: () => apiRequest<TemplateSummaryDto[]>(queryPath),
  })

  const { data: signers } = useQuery({
    queryKey: ['organization', 'signers'],
    queryFn: () => apiRequest<SignerDto[]>('/api/organization/signers'),
    enabled: createOpen,
  })

  const schema = useMemo(
    () =>
      z.object({
        name: z.string().trim().min(2, t('auth.validation.nameMin')).max(200),
        category: z.enum(['Certificate', 'HrDocument', 'Authorization', 'WarrantyService']),
        orientation: z.enum(['Landscape', 'Portrait']),
        baseStyle: z.enum(['ClassicAcademic', 'ModernMinimal', 'CorporateAuth', 'HrLetterhead', 'CustomUpload']),
        defaultValidityDays: z.string().trim(),
        primarySignerId: z.string(),
      }),
    [t],
  )

  type FormValues = z.infer<typeof schema>

  const {
    register,
    handleSubmit,
    reset,
    watch,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      name: '',
      category: 'Certificate',
      orientation: 'Landscape',
      baseStyle: 'ClassicAcademic',
      defaultValidityDays: '',
      primarySignerId: '',
    },
  })

  const watchedBaseStyle = watch('baseStyle')

  const openCreateFromPreset = (preset: TemplatePresetDefinition) => {
    setSelectedPresetForCreate(preset.id)
    setSelectedAccentForCreate(preset.defaultAccent)
    setSelectedSchemaForCreate(preset.defaultSchemaFields)
    reset({
      name: locale === 'tr' ? preset.sampleTitleTr : preset.sampleTitleEn,
      category: preset.defaultCategory,
      orientation: preset.defaultOrientation,
      baseStyle: preset.baseStyle,
      defaultValidityDays: preset.defaultValidityDays ? String(preset.defaultValidityDays) : '',
      primarySignerId: '',
    })
    setPreviewPreset(null)
    setCreateOpen(true)
  }

  const openCreateBlank = (customUpload = false) => {
    const defaultPreset = PRESET_MAP['royal-prestige']
    setSelectedPresetForCreate(defaultPreset.id)
    setSelectedAccentForCreate(defaultPreset.defaultAccent)
    setSelectedSchemaForCreate([])
    reset({
      name: '',
      category: 'Certificate',
      orientation: 'Landscape',
      baseStyle: customUpload ? 'CustomUpload' : 'ClassicAcademic',
      defaultValidityDays: '',
      primarySignerId: '',
    })
    setCreateOpen(true)
  }

  const createMutation = useMutation({
    mutationFn: (values: FormValues) => {
      const parsedDays = values.defaultValidityDays ? Number(values.defaultValidityDays) : null
      const defaultFields =
        values.baseStyle === 'CustomUpload'
          ? JSON.stringify({
              accentColor: '#0F172A',
              showQr: true,
              fields: [
                {
                  token: '{{Title}}',
                  x: 10,
                  y: 20,
                  width: 80,
                  fontSize: 24,
                  fontWeight: 'bold',
                  color: '#0F172A',
                  textAlign: 'center',
                },
                {
                  token: '{{RecipientName}}',
                  x: 15,
                  y: 44,
                  width: 70,
                  fontSize: 28,
                  fontWeight: 'bold',
                  color: '#0F172A',
                  textAlign: 'center',
                },
                {
                  token: '{{IssueDate}}',
                  x: 10,
                  y: 78,
                  width: 30,
                  fontSize: 11,
                  fontWeight: 'normal',
                  color: '#475569',
                  textAlign: 'left',
                },
                {
                  token: '{{QrCode}}',
                  x: 80,
                  y: 70,
                  width: 12,
                  fontSize: 10,
                  fontWeight: 'normal',
                  color: '#0F172A',
                  textAlign: 'left',
                },
              ],
            })
          : JSON.stringify({
              presetTheme: selectedPresetForCreate,
              accentColor: selectedAccentForCreate,
              showQr: true,
              showFingerprint: true,
            })

      return apiRequest<TemplateDetailDto>('/api/templates', {
        method: 'POST',
        body: {
          name: values.name,
          category: values.category,
          orientation: values.orientation,
          baseStyle: values.baseStyle,
          defaultValidityDays: parsedDays && Number.isFinite(parsedDays) && parsedDays > 0 ? parsedDays : null,
          primarySignerId: values.primarySignerId || null,
          secondarySignerId: null,
          layoutConfigJson: defaultFields,
          schemaFieldsJson: JSON.stringify(selectedSchemaForCreate),
        },
      })
    },
    onSuccess: (created) => {
      toast.success(t('templates.created'))
      setCreateOpen(false)
      reset()
      void queryClient.invalidateQueries({ queryKey: ['templates'] })
      navigate(`/templates/${created.id}/edit`)
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    },
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/api/templates/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      toast.success(t('templates.deleted'))
      void queryClient.invalidateQueries({ queryKey: ['templates'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    },
  })

  const handleDelete = (id: string) => {
    if (window.confirm(t('templates.deleteConfirm'))) {
      deleteMutation.mutate(id)
    }
  }

  const handleQuickPdfPreview = async (tpl: TemplateSummaryDto) => {
    setPdfPreviewingId(tpl.id)
    try {
      const schemaFields = parseJsonSafe<TemplateSchemaField[]>(tpl.latestSchemaFieldsJson, [])
      const sampleMeta: Record<string, string> = {}
      for (const sf of schemaFields) {
        sampleMeta[sf.key] = sf.label
      }
      const { blob } = await apiDownloadBlob(`/api/templates/${tpl.id}/preview-pdf`, {
        method: 'POST',
        body: {
          sampleRecipientName: 'Ahmet Emre Çelik',
          sampleTitle: tpl.name,
          sampleMetadataJson: JSON.stringify(sampleMeta),
        },
        fallbackFileName: `${tpl.name.toLowerCase().replace(/\s+/g, '-')}-preview.pdf`,
      })
      openBlobInNewTab(blob)
    } catch (err) {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    } finally {
      setPdfPreviewingId(null)
    }
  }

  const filteredPresets = useMemo(() => {
    return TEMPLATE_PRESETS.filter((preset) => {
      if (categoryFilter && preset.defaultCategory !== categoryFilter) {
        return false
      }
      if (finishFilter !== 'all' && preset.finish !== finishFilter) {
        return false
      }
      return true
    })
  }, [categoryFilter, finishFilter])

  return (
    <div className="space-y-8">
      {/* Page Header */}
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <p className="text-[11px] font-semibold tracking-[0.14em] text-[var(--text-muted)] uppercase">
            {t('templates.gallery.eyebrow')}
          </p>
          <h1 className="mt-1 text-xl font-semibold tracking-tight">{t('templates.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('templates.subtitle')}</p>
        </div>

        {canManage && (
          <div className="flex flex-wrap items-center gap-2">
            <Button size="sm" variant="outline" onClick={() => openCreateBlank(true)}>
              <Upload className="h-3.5 w-3.5" />
              <span>{t('templates.gallery.customBlank')}</span>
            </Button>
            <Button size="sm" onClick={() => openCreateBlank(false)}>
              <Plus className="h-4 w-4" />
              <span>{t('templates.newTemplate')}</span>
            </Button>
          </div>
        )}
      </div>

      {/* Category Filter Strip */}
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[var(--border-hairline)] pb-4">
        <div className="flex flex-wrap items-center gap-1.5">
          <Button
            size="sm"
            variant={categoryFilter === '' ? 'default' : 'outline'}
            onClick={() => setCategoryFilter('')}
          >
            {t('templates.allCategories')}
          </Button>
          {CATEGORIES.map((cat) => (
            <Button
              key={cat}
              size="sm"
              variant={categoryFilter === cat ? 'default' : 'outline'}
              onClick={() => setCategoryFilter(cat)}
            >
              {t(`verify.categories.${cat}`)}
            </Button>
          ))}
        </div>

        <div className="flex items-center gap-1 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-0.5">
          <button
            type="button"
            onClick={() => setFinishFilter('all')}
            className={`rounded px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer ${
              finishFilter === 'all'
                ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            {t('templates.gallery.allFinishes')}
          </button>
          <button
            type="button"
            onClick={() => setFinishFilter('light')}
            className={`inline-flex items-center gap-1 rounded px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer ${
              finishFilter === 'light'
                ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            <Sun className="h-3 w-3" />
            <span>{t('templates.gallery.finishLight')}</span>
          </button>
          <button
            type="button"
            onClick={() => setFinishFilter('dark')}
            className={`inline-flex items-center gap-1 rounded px-2.5 py-1 text-xs font-medium transition-colors cursor-pointer ${
              finishFilter === 'dark'
                ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                : 'text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            <Moon className="h-3 w-3" />
            <span>{t('templates.gallery.finishDark')}</span>
          </button>
        </div>
      </div>

      {/* SECTION 1: Organization Saved Templates with Real Miniature Visual Previews */}
      <section className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-base font-semibold tracking-tight">{t('templates.gallery.savedTitle')}</h2>
            <p className="text-xs text-[var(--text-secondary)]">{t('templates.gallery.savedSubtitle')}</p>
          </div>
          {templates && (
            <Badge variant="neutral" className="tabular-nums">
              {templates.length}
            </Badge>
          )}
        </div>

        {isLoading && (
          <div className="grid gap-5 md:grid-cols-2 xl:grid-cols-3">
            {Array.from({ length: 3 }).map((_, idx) => (
              <Skeleton key={idx} className="h-80 w-full rounded-lg" />
            ))}
          </div>
        )}

        {isError && (
          <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
            <span className="flex items-center gap-2">
              <AlertTriangle className="h-4 w-4" />
              {t('templates.errorLoad')}
            </span>
            <Button variant="outline" size="sm" onClick={() => void refetch()}>
              {t('common.retry')}
            </Button>
          </div>
        )}

        {templates && templates.length === 0 && (
          <div className="flex flex-col items-center justify-center gap-3 rounded-lg border border-dashed border-[var(--border-hairline)] py-12 text-center">
            <LayoutTemplate className="h-7 w-7 text-[var(--text-muted)]" />
            <p className="max-w-md text-sm text-[var(--text-secondary)]">{t('templates.empty')}</p>
          </div>
        )}

        {templates && templates.length > 0 && (
          <div className="grid gap-5 md:grid-cols-2 xl:grid-cols-3">
            {templates.map((tpl) => {
              const parsed = parsePresetLayout(tpl.latestLayoutConfigJson, tpl.baseStyle)
              const signerSnap = parseJsonSafe<SignerSnapshotParsed>(tpl.latestPrimarySignerSnapshotJson, {})
              const schemaFields = parseJsonSafe<TemplateSchemaField[]>(tpl.latestSchemaFieldsJson, [])
              const previewMetrics =
                schemaFields.length > 0
                  ? schemaFields.slice(0, 3).map((f) => ({ label: f.label, value: f.key }))
                  : undefined

              return (
                <article
                  key={tpl.id}
                  className="group flex flex-col overflow-hidden rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] transition-colors hover:border-[var(--border-strong)]"
                >
                  {/* Visual Miniature Stage — unobstructed certificate frame */}
                  <div className="flex min-h-[216px] items-center justify-center border-b border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4">
                    <div
                      className={`w-full overflow-hidden rounded shadow-sm ring-1 ring-black/10 dark:ring-white/10 ${
                        tpl.orientation === 'Portrait' ? 'max-w-[148px]' : 'max-w-[310px]'
                      }`}
                    >
                      <TemplatePreviewCard
                        presetTheme={parsed.presetTheme}
                        orientation={tpl.orientation}
                        category={tpl.category}
                        title={tpl.name}
                        organizationName={orgName}
                        verifiedDomain={orgDomain}
                        trustTier={orgTrustTier}
                        accentColor={parsed.accentColor}
                        bilingual={parsed.bilingual}
                        secondaryTitle={parsed.secondaryTitle}
                        primarySignerName={signerSnap.fullName || null}
                        primarySignerTitle={signerSnap.title || null}
                        metadata={previewMetrics}
                      />
                    </div>
                  </div>

                  {/* Card Footer */}
                  <div className="flex flex-1 flex-col justify-between p-4">
                    <div className="space-y-2">
                      <div className="flex flex-wrap items-center justify-between gap-1.5">
                        <Badge variant="neutral">{t(`verify.categories.${tpl.category}`)}</Badge>
                        <div className="flex items-center gap-1">
                          <Badge variant={tpl.isActive ? 'emerald' : 'amber'}>
                            {tpl.isActive ? t('templates.active') : t('templates.inactive')}
                          </Badge>
                          <Badge variant="blue" className="font-mono">
                            v{tpl.currentVersion}
                          </Badge>
                        </div>
                      </div>

                      <h3 className="line-clamp-1 text-sm font-semibold text-[var(--text-primary)]">{tpl.name}</h3>
                      <p className="text-[11px] font-medium text-[var(--text-muted)]">
                        {t(`templates.presets.${parsed.presetTheme}.name`)}
                      </p>

                      <div className="flex items-center justify-between text-xs text-[var(--text-muted)] tabular-nums">
                        <span>
                          {t(`templates.orientations.${tpl.orientation}`)} ·{' '}
                          {tpl.defaultValidityDays
                            ? t('templates.validityDays', { days: tpl.defaultValidityDays })
                            : t('templates.noDefaultValidity')}
                        </span>
                        <span>{formatDate(tpl.updatedAtUtc ?? tpl.createdAtUtc, locale)}</span>
                      </div>
                    </div>

                    <div className="mt-4 flex items-center gap-2 border-t border-[var(--border-hairline)] pt-3">
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        disabled={pdfPreviewingId === tpl.id}
                        onClick={() => void handleQuickPdfPreview(tpl)}
                      >
                        {pdfPreviewingId === tpl.id ? (
                          <Loader2 className="h-3.5 w-3.5 animate-spin" />
                        ) : (
                          <FileText className="h-3.5 w-3.5" />
                        )}
                        <span>{t('templates.gallery.pdfPreview')}</span>
                      </Button>

                      <Button asChild size="sm" variant="secondary" className="flex-1">
                        <Link to={`/templates/${tpl.id}/edit`}>
                          <span>{t('templates.openStudio')}</span>
                          <ArrowUpRight className="h-3.5 w-3.5" />
                        </Link>
                      </Button>

                      {canManage && (
                        <Button
                          type="button"
                          size="icon"
                          variant="ghost"
                          onClick={() => handleDelete(tpl.id)}
                          aria-label={t('templates.delete')}
                          className="h-8 w-8 shrink-0 text-[var(--text-muted)] hover:text-rose-600 dark:hover:text-rose-400"
                        >
                          <Trash2 className="h-4 w-4" />
                        </Button>
                      )}
                    </div>
                  </div>
                </article>
              )
            })}
          </div>
        )}
      </section>

      {/* SECTION 2: Ready-Made Visual Gallery (10 Curated Luxury Presets) */}
      <section className="space-y-4 border-t border-[var(--border-hairline)] pt-8">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <div className="flex items-center gap-2">
              <Sparkles className="h-4 w-4 text-amber-500" />
              <h2 className="text-base font-semibold tracking-tight">{t('templates.gallery.readyTitle')}</h2>
            </div>
            <p className="mt-0.5 text-xs text-[var(--text-secondary)]">{t('templates.gallery.readySubtitle')}</p>
          </div>
          <Badge variant="neutral" className="tabular-nums">
            {t('templates.gallery.presetsCount', { count: filteredPresets.length })}
          </Badge>
        </div>

        <div className="grid gap-5 md:grid-cols-2 xl:grid-cols-3">
          {filteredPresets.map((preset) => (
            <article
              key={preset.id}
              className="group flex flex-col overflow-hidden rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] transition-colors hover:border-[var(--border-strong)]"
            >
              {/* Clickable Live Miniature Stage — clean unobstructed frame */}
              <button
                type="button"
                onClick={() => {
                  setPreviewPreset(preset)
                  setPreviewOrientation(preset.defaultOrientation)
                }}
                className="flex min-h-[224px] w-full items-center justify-center border-b border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4 text-left cursor-pointer focus:outline-none"
              >
                <div
                  className={`w-full overflow-hidden rounded shadow-sm ring-1 ring-black/10 transition-transform duration-200 group-hover:scale-[1.015] dark:ring-white/10 ${
                    preset.defaultOrientation === 'Portrait' ? 'max-w-[152px]' : 'max-w-[320px]'
                  }`}
                >
                  <TemplatePreviewCard
                    presetTheme={preset.id}
                    orientation={preset.defaultOrientation}
                    category={preset.defaultCategory}
                    title={locale === 'tr' ? preset.sampleTitleTr : preset.sampleTitleEn}
                    recipientName={preset.sampleRecipient}
                    organizationName={orgName}
                    verifiedDomain={orgDomain}
                    trustTier={orgTrustTier}
                    accentColor={preset.defaultAccent}
                    bilingual={Boolean(preset.sampleSecondaryTitle)}
                    secondaryTitle={preset.sampleSecondaryTitle ?? ''}
                    metadata={preset.sampleMetadata}
                  />
                </div>
              </button>

              {/* Preset Metadata & Actions */}
              <div className="flex flex-1 flex-col justify-between p-4">
                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <h3 className="text-sm font-semibold text-[var(--text-primary)]">
                      {t(`templates.presets.${preset.id}.name`)}
                    </h3>
                    <span
                      className="h-3.5 w-3.5 shrink-0 rounded-full border border-black/15 dark:border-white/20"
                      style={{ backgroundColor: preset.defaultAccent }}
                      aria-hidden="true"
                    />
                  </div>
                  <p className="text-xs leading-relaxed text-[var(--text-secondary)]">
                    {t(`templates.presets.${preset.id}.desc`)}
                  </p>
                  <div className="flex flex-wrap items-center gap-1.5 pt-1">
                    <Badge variant="neutral">{t(`verify.categories.${preset.defaultCategory}`)}</Badge>
                    <span className="inline-flex items-center gap-1 rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-1.5 py-0.5 text-[10px] font-medium text-[var(--text-secondary)]">
                      {preset.finish === 'dark' ? (
                        <>
                          <Moon className="h-2.5 w-2.5" />
                          <span>{t('templates.gallery.finishDark')}</span>
                        </>
                      ) : (
                        <>
                          <Sun className="h-2.5 w-2.5" />
                          <span>{t('templates.gallery.finishLight')}</span>
                        </>
                      )}
                    </span>
                    <span className="text-[11px] text-[var(--text-muted)]">
                      {t(`templates.orientations.${preset.defaultOrientation}`)}
                    </span>
                  </div>
                </div>

                <div className="mt-4 flex items-center gap-2 border-t border-[var(--border-hairline)] pt-3">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      setPreviewPreset(preset)
                      setPreviewOrientation(preset.defaultOrientation)
                    }}
                  >
                    <Eye className="h-3.5 w-3.5" />
                    <span>{t('templates.gallery.previewLarge')}</span>
                  </Button>
                  {canManage && (
                    <Button
                      type="button"
                      size="sm"
                      className="flex-1"
                      onClick={() => openCreateFromPreset(preset)}
                    >
                      <Plus className="h-3.5 w-3.5" />
                      <span>{t('templates.gallery.usePreset')}</span>
                    </Button>
                  )}
                </div>
              </div>
            </article>
          ))}
        </div>
      </section>

      {/* Large Full-Size Visual Preview Lightbox Modal */}
      <Dialog open={Boolean(previewPreset)} onOpenChange={(open) => !open && setPreviewPreset(null)}>
        <DialogContent className="max-w-4xl">
          {previewPreset && (
            <>
              <DialogHeader>
                <div className="flex flex-wrap items-center justify-between gap-3 pr-6">
                  <div>
                    <DialogTitle>{t(`templates.presets.${previewPreset.id}.name`)}</DialogTitle>
                    <DialogDescription className="mt-1">
                      {t('templates.gallery.previewModalSubtitle')}
                    </DialogDescription>
                  </div>
                  <div className="flex items-center gap-1 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-0.5">
                    {ORIENTATIONS.map((orient) => (
                      <button
                        key={orient}
                        type="button"
                        onClick={() => setPreviewOrientation(orient)}
                        className={`rounded px-2.5 py-1 text-xs font-medium cursor-pointer ${
                          previewOrientation === orient
                            ? 'bg-[var(--bg-surface)] text-[var(--text-primary)] shadow-xs'
                            : 'text-[var(--text-secondary)]'
                        }`}
                      >
                        {t(`templates.orientations.${orient}`)}
                      </button>
                    ))}
                  </div>
                </div>
              </DialogHeader>

              <div className="flex items-center justify-center rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4 sm:p-6">
                <div
                  className={`w-full overflow-hidden rounded shadow-md ring-1 ring-black/15 dark:ring-white/15 ${
                    previewOrientation === 'Portrait' ? 'max-w-[440px]' : 'max-w-[780px]'
                  }`}
                >
                  <TemplatePreviewCard
                    presetTheme={previewPreset.id}
                    orientation={previewOrientation}
                    category={previewPreset.defaultCategory}
                    title={locale === 'tr' ? previewPreset.sampleTitleTr : previewPreset.sampleTitleEn}
                    recipientName={previewPreset.sampleRecipient}
                    organizationName={orgName}
                    verifiedDomain={orgDomain}
                    trustTier={orgTrustTier}
                    accentColor={previewPreset.defaultAccent}
                    bilingual={Boolean(previewPreset.sampleSecondaryTitle)}
                    secondaryTitle={previewPreset.sampleSecondaryTitle ?? ''}
                    metadata={previewPreset.sampleMetadata}
                  />
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2 pt-2">
                <div className="flex items-center gap-2 text-xs text-[var(--text-secondary)]">
                  <Badge variant="neutral">{t(`verify.categories.${previewPreset.defaultCategory}`)}</Badge>
                  <span>{t(`templates.presets.${previewPreset.id}.desc`)}</span>
                </div>
                <div className="flex items-center gap-2">
                  <Button type="button" variant="outline" onClick={() => setPreviewPreset(null)}>
                    {t('common.close')}
                  </Button>
                  {canManage && (
                    <Button
                      type="button"
                      onClick={() =>
                        openCreateFromPreset({
                          ...previewPreset,
                          defaultOrientation: previewOrientation,
                        })
                      }
                    >
                      <Plus className="h-4 w-4" />
                      <span>{t('templates.gallery.usePreset')}</span>
                    </Button>
                  )}
                </div>
              </div>
            </>
          )}
        </DialogContent>
      </Dialog>

      {/* Create Template Dialog */}
      <Dialog open={createOpen} onOpenChange={setCreateOpen}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t('templates.createModalTitle')}</DialogTitle>
            <DialogDescription>{t('templates.createModalDesc')}</DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmit((v) => createMutation.mutate(v))} className="space-y-4">
            {watchedBaseStyle !== 'CustomUpload' && (
              <div className="flex items-center justify-between rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-3 py-2 text-xs">
                <span className="font-medium text-[var(--text-primary)]">
                  {t('templates.gallery.presetSelectedNotice', {
                    preset: t(`templates.presets.${selectedPresetForCreate}.name`),
                  })}
                </span>
                <span
                  className="h-3.5 w-3.5 rounded-full border border-black/15"
                  style={{ backgroundColor: selectedAccentForCreate }}
                />
              </div>
            )}

            <div className="space-y-1.5">
              <Label htmlFor="tpl-name">{t('templates.fields.name')}</Label>
              <Input id="tpl-name" {...register('name')} />
              {errors.name && <p className="text-xs text-rose-600 dark:text-rose-400">{errors.name.message}</p>}
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="tpl-cat">{t('templates.fields.category')}</Label>
                <Select id="tpl-cat" {...register('category')}>
                  {CATEGORIES.map((c) => (
                    <option key={c} value={c}>
                      {t(`verify.categories.${c}`)}
                    </option>
                  ))}
                </Select>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="tpl-orient">{t('templates.fields.orientation')}</Label>
                <Select id="tpl-orient" {...register('orientation')}>
                  {ORIENTATIONS.map((o) => (
                    <option key={o} value={o}>
                      {t(`templates.orientations.${o}`)}
                    </option>
                  ))}
                </Select>
              </div>
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="tpl-style">{t('templates.fields.baseStyle')}</Label>
                <Select id="tpl-style" {...register('baseStyle')}>
                  {STYLES.map((s) => (
                    <option key={s} value={s}>
                      {t(`templates.styles.${s}`)}
                    </option>
                  ))}
                </Select>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="tpl-validity">{t('templates.fields.defaultValidityDays')}</Label>
                <Input id="tpl-validity" type="number" min={1} max={3650} placeholder="365" {...register('defaultValidityDays')} />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="tpl-signer">{t('templates.fields.primarySigner')}</Label>
              <Select id="tpl-signer" {...register('primarySignerId')}>
                <option value="">{t('templates.fields.none')}</option>
                {(signers ?? []).map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.fullName} — {s.title}
                  </option>
                ))}
              </Select>
            </div>

            <div className="flex justify-end gap-2 pt-2">
              <Button type="button" variant="outline" onClick={() => setCreateOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button type="submit" disabled={isSubmitting || createMutation.isPending}>
                {createMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('templates.newTemplate')}</span>
              </Button>
            </div>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
