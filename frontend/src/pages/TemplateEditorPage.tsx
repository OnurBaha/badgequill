import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AlertTriangle,
  ArrowLeft,
  Check,
  FileText,
  History,
  Layers,
  Loader2,
  Moon,
  Plus,
  QrCode,
  RotateCcw,
  Save,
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
  type PresetThemeId,
} from '@/config/templatePresets'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiDownloadBlob, apiRequest, openBlobInNewTab } from '@/lib/api'
import { formatDateTime, parseJsonSafe } from '@/lib/utils'
import { TemplatePreviewCard } from '@/components/templates/TemplatePreviewCard'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import type {
  DocumentCategory,
  SignerDto,
  TemplateBaseStyle,
  TemplateDetailDto,
  TemplateOrientation,
  TemplateOverlayField,
  TemplateSchemaField,
  TemplateVersionDto,
} from '@/types/api'

const BUILTIN_TOKENS = [
  '{{RecipientName}}',
  '{{Title}}',
  '{{Category}}',
  '{{IssueDate}}',
  '{{ExpiryDate}}',
  '{{DocumentCode}}',
  '{{OrganizationName}}',
  '{{QrCode}}',
  '{{OrgLogo}}',
  '{{Signature1}}',
  '{{Signature2}}',
] as const

interface RawLayoutJson {
  presetTheme?: string
  accentColor?: string
  showQr?: boolean
  showFingerprint?: boolean
  bilingual?: boolean
  secondaryTitle?: string
  fields?: Array<{
    token?: string
    x?: number
    y?: number
    width?: number
    fontSize?: number
    fontWeight?: string
    color?: string
    textAlign?: string
  }>
}

function hydrateOverlayFields(layoutJson: string): TemplateOverlayField[] {
  const parsed = parseJsonSafe<RawLayoutJson>(layoutJson, {})
  if (!Array.isArray(parsed.fields)) {
    return []
  }

  return parsed.fields
    .filter((f) => Boolean(f.token))
    .map((f, index) => ({
      id: `layer-${index}-${f.token}`,
      token: f.token ?? '{{RecipientName}}',
      x: typeof f.x === 'number' ? f.x : 10,
      y: typeof f.y === 'number' ? f.y : 10,
      width: typeof f.width === 'number' ? f.width : 35,
      fontSize: typeof f.fontSize === 'number' ? f.fontSize : 14,
      fontWeight: f.fontWeight === 'bold' || f.fontWeight === 'semibold' ? f.fontWeight : 'normal',
      color: f.color && /^#[0-9a-fA-F]{6}$/.test(f.color) ? f.color : '#0F172A',
      textAlign: f.textAlign === 'center' || f.textAlign === 'right' ? f.textAlign : 'left',
    }))
}

function previewTokenText(token: string, orgName: string, templateName: string): string {
  switch (token) {
    case '{{RecipientName}}':
      return 'Ahmet Emre Çelik'
    case '{{Title}}':
      return templateName || 'Credential Title'
    case '{{Category}}':
      return 'Certificate'
    case '{{IssueDate}}':
      return '16 Dec 2026'
    case '{{ExpiryDate}}':
      return '16 Dec 2027'
    case '{{DocumentCode}}':
      return brandConfig.sampleValidCode
    case '{{OrganizationName}}':
      return orgName
    case '{{QrCode}}':
      return 'QR'
    case '{{OrgLogo}}':
      return 'LOGO'
    case '{{Signature1}}':
      return 'SIGNATURE 1'
    case '{{Signature2}}':
      return 'SIGNATURE 2'
    default:
      return token
  }
}

export function TemplateEditorPage() {
  const { id = '' } = useParams<{ id: string }>()
  const { user } = useAuth()
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  const canManage = user?.role === 'OrgAdmin' || user?.role === 'Approver'
  const orgName = user?.organization?.name || brandConfig.brandName
  const orgDomain = user?.organization?.websiteDomain ?? null
  const orgTrustTier = user?.organization?.trustTier ?? 'OfficiallyVerified'

  const { data: template, isLoading, isError, refetch } = useQuery({
    queryKey: ['template', id],
    queryFn: () => apiRequest<TemplateDetailDto>(`/api/templates/${id}`),
    enabled: Boolean(id),
  })

  const { data: versions } = useQuery({
    queryKey: ['template-versions', id],
    queryFn: () => apiRequest<TemplateVersionDto[]>(`/api/templates/${id}/versions`),
    enabled: Boolean(id),
  })

  const { data: signers } = useQuery({
    queryKey: ['organization', 'signers'],
    queryFn: () => apiRequest<SignerDto[]>('/api/organization/signers'),
  })

  // Editor state synced from latest version
  const [name, setName] = useState('')
  const [category, setCategory] = useState<DocumentCategory>('Certificate')
  const [orientation, setOrientation] = useState<TemplateOrientation>('Landscape')
  const [baseStyle, setBaseStyle] = useState<TemplateBaseStyle>('ClassicAcademic')
  const [presetTheme, setPresetTheme] = useState<PresetThemeId>('royal-prestige')
  const [defaultValidityDays, setDefaultValidityDays] = useState('')
  const [isActive, setIsActive] = useState(true)
  const [primarySignerId, setPrimarySignerId] = useState('')
  const [secondarySignerId, setSecondarySignerId] = useState('')
  const [accentColor, setAccentColor] = useState('#C6A15B')
  const [bilingual, setBilingual] = useState(false)
  const [secondaryTitle, setSecondaryTitle] = useState('')
  const [overlayFields, setOverlayFields] = useState<TemplateOverlayField[]>([])
  const [schemaFields, setSchemaFields] = useState<TemplateSchemaField[]>([])
  const [selectedFieldId, setSelectedFieldId] = useState<string | null>(null)
  const [newSchemaKey, setNewSchemaKey] = useState('')
  const [newSchemaLabel, setNewSchemaLabel] = useState('')
  const [localBgUrl, setLocalBgUrl] = useState<string | null>(null)
  const [snapCenterActive, setSnapCenterActive] = useState(false)
  const [previewBusy, setPreviewBusy] = useState(false)

  const canvasRef = useRef<HTMLDivElement | null>(null)
  const bgInputRef = useRef<HTMLInputElement | null>(null)
  const dragState = useRef<{
    fieldId: string
    startClientX: number
    startClientY: number
    origX: number
    origY: number
  } | null>(null)

  const applyVersionToEditor = (tpl: TemplateDetailDto, ver: TemplateVersionDto) => {
    setName(tpl.name)
    setCategory(tpl.category)
    setOrientation(ver.orientation)
    setBaseStyle(ver.baseStyle)
    setDefaultValidityDays(tpl.defaultValidityDays ? String(tpl.defaultValidityDays) : '')
    setIsActive(tpl.isActive)
    setPrimarySignerId(ver.primarySignerId ?? '')
    setSecondarySignerId(ver.secondarySignerId ?? '')

    const parsedLayout = parsePresetLayout(ver.layoutConfigJson, ver.baseStyle)
    setPresetTheme(parsedLayout.presetTheme)
    setAccentColor(parsedLayout.accentColor)
    setBilingual(parsedLayout.bilingual)
    setSecondaryTitle(parsedLayout.secondaryTitle)

    const hydrated = hydrateOverlayFields(ver.layoutConfigJson)
    setOverlayFields(hydrated)
    setSelectedFieldId(hydrated[0]?.id ?? null)
    setSchemaFields(parseJsonSafe<TemplateSchemaField[]>(ver.schemaFieldsJson, []))
  }

  useEffect(() => {
    if (template) {
      applyVersionToEditor(template, template.latestVersion)
    }
  }, [template])

  useEffect(() => {
    return () => {
      if (localBgUrl) {
        URL.revokeObjectURL(localBgUrl)
      }
    }
  }, [localBgUrl])

  const activePresetDef = PRESET_MAP[presetTheme]

  const selectPresetTheme = (nextId: PresetThemeId) => {
    const def = PRESET_MAP[nextId]
    setPresetTheme(nextId)
    setBaseStyle(def.baseStyle)
    setAccentColor(def.defaultAccent)
  }

  const selectedField = useMemo(
    () => overlayFields.find((f) => f.id === selectedFieldId) ?? null,
    [overlayFields, selectedFieldId],
  )

  const updateSelectedField = (patch: Partial<TemplateOverlayField>) => {
    if (!selectedFieldId) return
    setOverlayFields((prev) => prev.map((f) => (f.id === selectedFieldId ? { ...f, ...patch } : f)))
  }

  const addOverlayToken = (token: string) => {
    const isMedia = token === '{{QrCode}}' || token === '{{OrgLogo}}' || token.startsWith('{{Signature')
    const newField: TemplateOverlayField = {
      id: `layer-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
      token,
      x: isMedia ? 78 : 15,
      y: isMedia ? 72 : Math.min(20 + overlayFields.length * 8, 82),
      width: isMedia ? 14 : 60,
      fontSize: token === '{{RecipientName}}' ? 26 : token === '{{Title}}' ? 20 : 13,
      fontWeight: token === '{{RecipientName}}' || token === '{{Title}}' ? 'bold' : 'normal',
      color: '#0F172A',
      textAlign: isMedia ? 'left' : 'center',
    }
    setOverlayFields((prev) => [...prev, newField])
    setSelectedFieldId(newField.id)
    if (baseStyle !== 'CustomUpload') {
      setBaseStyle('CustomUpload')
    }
  }

  const removeOverlayField = (fieldId: string) => {
    setOverlayFields((prev) => prev.filter((f) => f.id !== fieldId))
    if (selectedFieldId === fieldId) {
      setSelectedFieldId(null)
    }
  }

  const addSchemaField = () => {
    const cleanKey = newSchemaKey.trim().replace(/[^a-zA-Z0-9_]/g, '')
    const cleanLabel = newSchemaLabel.trim()
    if (!cleanKey || !cleanLabel) return
    if (schemaFields.some((s) => s.key.toLowerCase() === cleanKey.toLowerCase())) return
    setSchemaFields((prev) => [...prev, { key: cleanKey, label: cleanLabel }])
    setNewSchemaKey('')
    setNewSchemaLabel('')
  }

  const handlePointerDown = (e: React.PointerEvent<HTMLDivElement>, field: TemplateOverlayField) => {
    if (!canManage) return
    e.stopPropagation()
    e.currentTarget.setPointerCapture(e.pointerId)
    setSelectedFieldId(field.id)
    dragState.current = {
      fieldId: field.id,
      startClientX: e.clientX,
      startClientY: e.clientY,
      origX: field.x,
      origY: field.y,
    }
  }

  const handlePointerMove = (e: React.PointerEvent<HTMLDivElement>, field: TemplateOverlayField) => {
    const state = dragState.current
    const canvas = canvasRef.current
    if (!state || state.fieldId !== field.id || !canvas) return

    const rect = canvas.getBoundingClientRect()
    if (rect.width <= 0 || rect.height <= 0) return

    const dxPct = ((e.clientX - state.startClientX) / rect.width) * 100
    const dyPct = ((e.clientY - state.startClientY) / rect.height) * 100

    let nextX = Math.max(0, Math.min(95, Math.round((state.origX + dxPct) * 2) / 2))
    const nextY = Math.max(0, Math.min(94, Math.round((state.origY + dyPct) * 2) / 2))

    const center = nextX + field.width / 2
    if (Math.abs(center - 50) < 1.5) {
      nextX = Math.max(0, Math.round((50 - field.width / 2) * 2) / 2)
      setSnapCenterActive(true)
    } else {
      setSnapCenterActive(false)
    }

    setOverlayFields((prev) => prev.map((f) => (f.id === field.id ? { ...f, x: nextX, y: nextY } : f)))
  }

  const handlePointerUp = () => {
    dragState.current = null
    setSnapCenterActive(false)
  }

  const handleCanvasKeyDown = (e: React.KeyboardEvent<HTMLDivElement>) => {
    if (!selectedField || !canManage) return
    const step = e.shiftKey ? 0.5 : 1
    if (e.key === 'ArrowLeft') {
      e.preventDefault()
      updateSelectedField({ x: Math.max(0, selectedField.x - step) })
    } else if (e.key === 'ArrowRight') {
      e.preventDefault()
      updateSelectedField({ x: Math.min(95, selectedField.x + step) })
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      updateSelectedField({ y: Math.max(0, selectedField.y - step) })
    } else if (e.key === 'ArrowDown') {
      e.preventDefault()
      updateSelectedField({ y: Math.min(94, selectedField.y + step) })
    } else if (e.key === 'Delete' || e.key === 'Backspace') {
      e.preventDefault()
      removeOverlayField(selectedField.id)
    }
  }

  const saveMutation = useMutation({
    mutationFn: () => {
      const parsedDays = defaultValidityDays.trim() ? Number(defaultValidityDays) : null
      const layoutPayload = {
        presetTheme,
        accentColor,
        showQr: true,
        showFingerprint: true,
        bilingual,
        secondaryTitle: bilingual && secondaryTitle.trim() ? secondaryTitle.trim() : undefined,
        fields: overlayFields.map(({ token, x, y, width, fontSize, fontWeight, color, textAlign }) => ({
          token,
          x,
          y,
          width,
          fontSize,
          fontWeight,
          color,
          textAlign,
        })),
      }

      return apiRequest<TemplateDetailDto>(`/api/templates/${id}`, {
        method: 'PUT',
        body: {
          name: name.trim(),
          category,
          orientation,
          baseStyle,
          defaultValidityDays: parsedDays && Number.isFinite(parsedDays) && parsedDays > 0 ? parsedDays : null,
          isActive,
          primarySignerId: primarySignerId || null,
          secondarySignerId: secondarySignerId || null,
          layoutConfigJson: JSON.stringify(layoutPayload),
          schemaFieldsJson: JSON.stringify(schemaFields),
        },
      })
    },
    onSuccess: (updated) => {
      toast.success(t('templates.savedVersion', { version: updated.currentVersion }))
      void queryClient.invalidateQueries({ queryKey: ['template', id] })
      void queryClient.invalidateQueries({ queryKey: ['template-versions', id] })
      void queryClient.invalidateQueries({ queryKey: ['templates'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    },
  })

  const uploadBgMutation = useMutation({
    mutationFn: (file: File) => {
      const formData = new FormData()
      formData.append('file', file)
      return apiRequest<TemplateDetailDto>(`/api/templates/${id}/background`, {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: () => {
      toast.success(t('templates.studio.backgroundUploaded'))
      setBaseStyle('CustomUpload')
      void queryClient.invalidateQueries({ queryKey: ['template', id] })
      void queryClient.invalidateQueries({ queryKey: ['template-versions', id] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    },
  })

  const handleBackgroundFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    if (!file) return
    if (localBgUrl) {
      URL.revokeObjectURL(localBgUrl)
    }
    setLocalBgUrl(URL.createObjectURL(file))
    uploadBgMutation.mutate(file)
    e.target.value = ''
  }

  const handlePreviewPdf = async () => {
    setPreviewBusy(true)
    try {
      const sampleMeta: Record<string, string> = {}
      for (const sf of schemaFields) {
        sampleMeta[sf.key] = sf.label
      }
      const { blob } = await apiDownloadBlob(`/api/templates/${id}/preview-pdf`, {
        method: 'POST',
        body: {
          sampleRecipientName: 'Ahmet Emre Çelik',
          sampleTitle: name || template?.name,
          sampleMetadataJson: JSON.stringify(sampleMeta),
        },
        fallbackFileName: `template-preview.pdf`,
      })
      openBlobInNewTab(blob)
    } catch (err) {
      toast.error(err instanceof ApiError ? err.message : t('templates.errorLoad'))
    } finally {
      setPreviewBusy(false)
    }
  }

  const primarySigner = signers?.find((s) => s.id === primarySignerId)
  const secondarySigner = signers?.find((s) => s.id === secondarySignerId)
  const allTokens = [
    ...BUILTIN_TOKENS,
    ...schemaFields.map((sf) => `{{${sf.key}}}`),
  ]

  const previewMetrics = useMemo(() => {
    if (schemaFields.length > 0) {
      return schemaFields.slice(0, 4).map((sf) => ({ label: sf.label, value: sf.key }))
    }
    return activePresetDef.sampleMetadata
  }, [schemaFields, activePresetDef])

  if (isLoading) {
    return (
      <div className="space-y-6">
        <Skeleton className="h-10 w-64" />
        <Skeleton className="h-[520px] w-full" />
      </div>
    )
  }

  if (isError || !template) {
    return (
      <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
        <span className="flex items-center gap-2">
          <AlertTriangle className="h-4 w-4" />
          {t('templates.errorLoad')}
        </span>
        <Button variant="outline" size="sm" onClick={() => void refetch()}>
          {t('common.retry')}
        </Button>
      </div>
    )
  }

  return (
    <div className="space-y-6">
      {/* Top Studio Header */}
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-[var(--border-hairline)] pb-4">
        <div className="space-y-1">
          <Link
            to="/templates"
            className="inline-flex items-center gap-1 text-xs font-medium text-[var(--text-secondary)] hover:text-[var(--text-primary)]"
          >
            <ArrowLeft className="h-3.5 w-3.5" />
            <span>{t('templates.studio.backToList')}</span>
          </Link>
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-lg font-semibold tracking-tight">{template.name}</h1>
            <Badge variant="blue" className="font-mono">
              {t('templates.version', { version: template.currentVersion })}
            </Badge>
            {baseStyle !== 'CustomUpload' && (
              <Badge variant="neutral">{t(`templates.presets.${presetTheme}.name`)}</Badge>
            )}
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <Button variant="outline" size="sm" onClick={() => void handlePreviewPdf()} disabled={previewBusy}>
            {previewBusy ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <FileText className="h-3.5 w-3.5" />}
            <span>{previewBusy ? t('templates.studio.previewGenerating') : t('templates.studio.previewPdf')}</span>
          </Button>
          {canManage && (
            <Button size="sm" onClick={() => saveMutation.mutate()} disabled={saveMutation.isPending || !name.trim()}>
              {saveMutation.isPending ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <Save className="h-3.5 w-3.5" />}
              <span>{t('templates.studio.saveNewVersion')}</span>
            </Button>
          )}
        </div>
      </div>

      <Tabs defaultValue="canvas">
        <TabsList>
          <TabsTrigger value="canvas">
            <Layers className="h-3.5 w-3.5" />
            <span>{t('templates.studio.tabCanvas')}</span>
          </TabsTrigger>
          <TabsTrigger value="history">
            <History className="h-3.5 w-3.5" />
            <span>
              {t('templates.studio.tabHistory')} ({versions?.length ?? template.currentVersion})
            </span>
          </TabsTrigger>
        </TabsList>

        <TabsContent value="canvas">
          <div className="grid gap-6 xl:grid-cols-12">
            {/* Left Rail: Template Configuration */}
            <div className="space-y-5 xl:col-span-3">
              <div className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-4">
                <div className="space-y-1.5">
                  <Label htmlFor="st-name">{t('templates.fields.name')}</Label>
                  <Input id="st-name" value={name} onChange={(e) => setName(e.target.value)} disabled={!canManage} />
                </div>

                <div className="grid gap-2.5 sm:grid-cols-2 xl:grid-cols-1">
                  <div className="space-y-1.5">
                    <Label htmlFor="st-cat">{t('templates.fields.category')}</Label>
                    <Select
                      id="st-cat"
                      value={category}
                      onChange={(e) => setCategory(e.target.value as DocumentCategory)}
                      disabled={!canManage}
                    >
                      {(['Certificate', 'HrDocument', 'Authorization', 'WarrantyService'] as const).map((c) => (
                        <option key={c} value={c}>
                          {t(`verify.categories.${c}`)}
                        </option>
                      ))}
                    </Select>
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="st-orient">{t('templates.fields.orientation')}</Label>
                    <Select
                      id="st-orient"
                      value={orientation}
                      onChange={(e) => setOrientation(e.target.value as TemplateOrientation)}
                      disabled={!canManage}
                    >
                      <option value="Landscape">{t('templates.orientations.Landscape')}</option>
                      <option value="Portrait">{t('templates.orientations.Portrait')}</option>
                    </Select>
                  </div>

                  <div className="space-y-1.5">
                    <Label htmlFor="st-days">{t('templates.fields.defaultValidityDays')}</Label>
                    <Input
                      id="st-days"
                      type="number"
                      min={1}
                      max={3650}
                      value={defaultValidityDays}
                      onChange={(e) => setDefaultValidityDays(e.target.value)}
                      disabled={!canManage}
                    />
                  </div>
                </div>

                {/* Accent Swatches & Picker */}
                {baseStyle !== 'CustomUpload' && (
                  <div className="space-y-2 border-t border-[var(--border-hairline)] pt-3">
                    <div className="flex items-center justify-between">
                      <Label>{t('templates.studio.accentColor')}</Label>
                      {canManage && accentColor.toUpperCase() !== activePresetDef.defaultAccent.toUpperCase() && (
                        <button
                          type="button"
                          onClick={() => setAccentColor(activePresetDef.defaultAccent)}
                          className="inline-flex items-center gap-1 text-[11px] text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                        >
                          <RotateCcw className="h-2.5 w-2.5" />
                          <span>{t('templates.studio.resetAccent')}</span>
                        </button>
                      )}
                    </div>
                    <div className="flex items-center gap-1.5">
                      {activePresetDef.swatches.map((hex) => {
                        const active = accentColor.toUpperCase() === hex.toUpperCase()
                        return (
                          <button
                            key={hex}
                            type="button"
                            disabled={!canManage}
                            onClick={() => setAccentColor(hex)}
                            style={{ backgroundColor: hex }}
                            className={`flex h-6 w-6 items-center justify-center rounded-full border transition-transform cursor-pointer ${
                              active
                                ? 'scale-110 border-[var(--text-primary)] ring-2 ring-[var(--text-primary)]/20'
                                : 'border-black/15 dark:border-white/20'
                            }`}
                            aria-label={hex}
                          >
                            {active && <Check className="h-3 w-3 text-white drop-shadow-xs" />}
                          </button>
                        )
                      })}
                      <Input
                        type="color"
                        value={accentColor}
                        onChange={(e) => setAccentColor(e.target.value)}
                        disabled={!canManage}
                        className="ml-auto h-7 w-9 cursor-pointer p-0.5"
                        aria-label={t('templates.studio.accentColor')}
                      />
                    </div>
                  </div>
                )}

                <div className="space-y-1.5 border-t border-[var(--border-hairline)] pt-3">
                  <Label htmlFor="st-p-signer">{t('templates.fields.primarySigner')}</Label>
                  <Select
                    id="st-p-signer"
                    value={primarySignerId}
                    onChange={(e) => setPrimarySignerId(e.target.value)}
                    disabled={!canManage}
                  >
                    <option value="">{t('templates.fields.none')}</option>
                    {(signers ?? []).map((s) => (
                      <option key={s.id} value={s.id}>
                        {s.fullName}
                      </option>
                    ))}
                  </Select>
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="st-s-signer">{t('templates.fields.secondarySigner')}</Label>
                  <Select
                    id="st-s-signer"
                    value={secondarySignerId}
                    onChange={(e) => setSecondarySignerId(e.target.value)}
                    disabled={!canManage}
                  >
                    <option value="">{t('templates.fields.none')}</option>
                    {(signers ?? []).map((s) => (
                      <option key={s.id} value={s.id}>
                        {s.fullName}
                      </option>
                    ))}
                  </Select>
                </div>

                <div className="flex items-center justify-between pt-1">
                  <Label htmlFor="st-active">{t('templates.fields.isActive')}</Label>
                  <Switch id="st-active" checked={isActive} onCheckedChange={setIsActive} disabled={!canManage} />
                </div>

                <div className="space-y-2 border-t border-[var(--border-hairline)] pt-3">
                  <div className="flex items-center justify-between">
                    <Label htmlFor="st-bilingual">{t('bilingual.toggle')}</Label>
                    <Switch
                      id="st-bilingual"
                      checked={bilingual}
                      onCheckedChange={setBilingual}
                      disabled={!canManage}
                    />
                  </div>
                  {bilingual && (
                    <Input
                      value={secondaryTitle}
                      onChange={(e) => setSecondaryTitle(e.target.value)}
                      placeholder={t('bilingual.secondaryTitle')}
                      disabled={!canManage}
                      className="h-8 text-xs"
                    />
                  )}
                </div>

                {canManage && (
                  <div className="space-y-2 border-t border-[var(--border-hairline)] pt-3">
                    <input
                      ref={bgInputRef}
                      type="file"
                      accept="image/png,image/jpeg"
                      onChange={handleBackgroundFileChange}
                      className="hidden"
                    />
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      className="w-full"
                      disabled={uploadBgMutation.isPending}
                      onClick={() => bgInputRef.current?.click()}
                    >
                      {uploadBgMutation.isPending ? (
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                      ) : (
                        <Upload className="h-3.5 w-3.5" />
                      )}
                      <span>{t('templates.studio.uploadBackground')}</span>
                    </Button>
                  </div>
                )}
              </div>

              {/* Schema Fields Editor */}
              <div className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-4">
                <p className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  {t('templates.studio.schemaFields')}
                </p>
                <div className="space-y-1.5">
                  {schemaFields.map((sf) => (
                    <div
                      key={sf.key}
                      className="flex items-center justify-between rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] px-2.5 py-1.5 text-xs"
                    >
                      <div className="min-w-0">
                        <span className="font-mono text-[11px] font-medium">{sf.key}</span>
                        <span className="ml-1.5 text-[var(--text-muted)]">{sf.label}</span>
                      </div>
                      {canManage && (
                        <button
                          type="button"
                          onClick={() => setSchemaFields((prev) => prev.filter((item) => item.key !== sf.key))}
                          className="text-[var(--text-muted)] hover:text-rose-600 cursor-pointer"
                          aria-label={sf.key}
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                        </button>
                      )}
                    </div>
                  ))}
                </div>

                {canManage && (
                  <div className="space-y-2 pt-1">
                    <Input
                      value={newSchemaKey}
                      onChange={(e) => setNewSchemaKey(e.target.value)}
                      placeholder={t('templates.studio.schemaKey')}
                      className="h-8 font-mono text-xs"
                    />
                    <Input
                      value={newSchemaLabel}
                      onChange={(e) => setNewSchemaLabel(e.target.value)}
                      placeholder={t('templates.studio.schemaLabel')}
                      className="h-8 text-xs"
                    />
                    <Button type="button" variant="secondary" size="sm" className="w-full" onClick={addSchemaField}>
                      <Plus className="h-3.5 w-3.5" />
                      <span>{t('templates.studio.addSchemaField')}</span>
                    </Button>
                  </div>
                )}
              </div>
            </div>

            {/* Center Stage: Live A4 Visual Canvas + 10-Preset Visual Switcher */}
            <div className="space-y-4 xl:col-span-6">
              <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--text-secondary)]">
                <span>
                  {baseStyle === 'CustomUpload'
                    ? t('templates.studio.canvasHint')
                    : t('templates.studio.builtInPreviewNote')}
                </span>
                {snapCenterActive && <Badge variant="emerald">{t('templates.studio.snapCenter')}</Badge>}
              </div>

              <div className="flex items-center justify-center rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4 sm:p-6">
                {baseStyle === 'CustomUpload' ? (
                  <div
                    ref={canvasRef}
                    tabIndex={0}
                    onKeyDown={handleCanvasKeyDown}
                    onClick={() => setSelectedFieldId(null)}
                    className="relative w-full overflow-hidden rounded border border-slate-300 bg-white text-slate-900 shadow-sm outline-none select-none"
                    style={{
                      aspectRatio: orientation === 'Landscape' ? '297 / 210' : '210 / 297',
                      maxWidth: orientation === 'Landscape' ? '680px' : '460px',
                    }}
                  >
                    {localBgUrl ? (
                      <img
                        src={localBgUrl}
                        alt={name}
                        className="pointer-events-none absolute inset-0 h-full w-full object-contain"
                      />
                    ) : (
                      <div
                        className="pointer-events-none absolute inset-0 opacity-40"
                        style={{
                          backgroundImage:
                            'linear-gradient(to right, #cbd5e1 1px, transparent 1px), linear-gradient(to bottom, #cbd5e1 1px, transparent 1px)',
                          backgroundSize: '24px 24px',
                        }}
                      />
                    )}

                    {snapCenterActive && (
                      <div className="pointer-events-none absolute inset-y-0 left-1/2 w-px -translate-x-1/2 bg-emerald-500" />
                    )}

                    {overlayFields.map((field) => {
                      const isSelected = field.id === selectedFieldId
                      const isQr = field.token === '{{QrCode}}'
                      return (
                        <div
                          key={field.id}
                          onPointerDown={(e) => handlePointerDown(e, field)}
                          onPointerMove={(e) => handlePointerMove(e, field)}
                          onPointerUp={handlePointerUp}
                          onClick={(e) => {
                            e.stopPropagation()
                            setSelectedFieldId(field.id)
                          }}
                          style={{
                            left: `${field.x}%`,
                            top: `${field.y}%`,
                            width: `${field.width}%`,
                            color: field.color,
                            fontSize: `${Math.max(9, Math.round(field.fontSize * 0.72))}px`,
                            fontWeight: field.fontWeight === 'bold' ? 700 : field.fontWeight === 'semibold' ? 600 : 400,
                            textAlign: field.textAlign,
                          }}
                          className={`absolute cursor-move rounded px-1 py-0.5 transition-shadow ${
                            isSelected
                              ? 'ring-2 ring-blue-500 bg-blue-500/10'
                              : 'ring-1 ring-dashed ring-slate-400/70 hover:ring-slate-600'
                          }`}
                        >
                          {isQr ? (
                            <div className="flex aspect-square w-full items-center justify-center border border-slate-300 bg-white">
                              <QrCode className="h-3/4 w-3/4 text-slate-900" />
                            </div>
                          ) : (
                            <span className="block truncate leading-tight">
                              {previewTokenText(field.token, orgName, name)}
                            </span>
                          )}
                        </div>
                      )
                    })}
                  </div>
                ) : (
                  <div
                    className="w-full overflow-hidden rounded shadow-md ring-1 ring-black/15 dark:ring-white/15"
                    style={{ maxWidth: orientation === 'Landscape' ? '680px' : '450px' }}
                  >
                    <TemplatePreviewCard
                      presetTheme={presetTheme}
                      orientation={orientation}
                      category={category}
                      title={name || template.name}
                      recipientName="Ahmet Emre Çelik"
                      organizationName={orgName}
                      verifiedDomain={orgDomain}
                      trustTier={orgTrustTier}
                      accentColor={accentColor}
                      bilingual={bilingual}
                      secondaryTitle={secondaryTitle}
                      primarySignerName={primarySigner?.fullName ?? null}
                      primarySignerTitle={primarySigner?.title ?? null}
                      secondarySignerName={secondarySigner?.fullName ?? null}
                      secondarySignerTitle={secondarySigner?.title ?? null}
                      metadata={previewMetrics}
                    />
                  </div>
                )}
              </div>

              {/* 10-Preset Live Design Switcher Strip */}
              <div className="space-y-2.5 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-4">
                <div className="flex items-center justify-between gap-2">
                  <p className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                    {t('templates.studio.presetDesign')}
                  </p>
                  {canManage && (
                    <button
                      type="button"
                      onClick={() => setBaseStyle('CustomUpload')}
                      className={`rounded px-2 py-0.5 text-[11px] font-medium transition-colors cursor-pointer ${
                        baseStyle === 'CustomUpload'
                          ? 'bg-[var(--bg-muted)] text-[var(--text-primary)]'
                          : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                      }`}
                    >
                      {t('templates.studio.switchToCustom')}
                    </button>
                  )}
                </div>

                <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
                  {TEMPLATE_PRESETS.map((preset) => {
                    const isSelected = baseStyle !== 'CustomUpload' && presetTheme === preset.id
                    return (
                      <button
                        key={preset.id}
                        type="button"
                        disabled={!canManage}
                        onClick={() => selectPresetTheme(preset.id)}
                        className={`flex flex-col gap-1.5 rounded-md border p-2 text-left transition-colors cursor-pointer ${
                          isSelected
                            ? 'border-[var(--text-primary)] bg-[var(--bg-muted)]/70'
                            : 'border-[var(--border-hairline)] bg-[var(--bg-surface)] hover:border-[var(--border-strong)]'
                        }`}
                      >
                        <div className="flex items-center justify-between">
                          <span
                            className="h-3 w-3 rounded-full border border-black/15 dark:border-white/20"
                            style={{ backgroundColor: preset.defaultAccent }}
                          />
                          {preset.finish === 'dark' ? (
                            <Moon className="h-2.5 w-2.5 text-[var(--text-muted)]" />
                          ) : (
                            <Sun className="h-2.5 w-2.5 text-[var(--text-muted)]" />
                          )}
                        </div>
                        <span className="line-clamp-2 text-[11px] leading-tight font-medium text-[var(--text-primary)]">
                          {t(`templates.presets.${preset.id}.name`)}
                        </span>
                      </button>
                    )
                  })}
                </div>
              </div>

              {/* Dynamic Token Palette (for CustomUpload mode) */}
              {canManage && (
                <div className="rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-3.5">
                  <p className="mb-2 text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                    {t('templates.studio.addToken')}
                  </p>
                  <div className="flex flex-wrap gap-1.5">
                    {allTokens.map((tok) => (
                      <Button
                        key={tok}
                        type="button"
                        variant="outline"
                        size="sm"
                        onClick={() => addOverlayToken(tok)}
                        className="h-7 font-mono text-[11px]"
                      >
                        <Plus className="h-3 w-3" />
                        <span>{tok}</span>
                      </Button>
                    ))}
                  </div>
                </div>
              )}
            </div>

            {/* Right Rail: Properties Inspector & Layer Stack */}
            <div className="space-y-4 xl:col-span-3">
              <div className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-4">
                <p className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  {t('templates.studio.inspector')}
                </p>

                {!selectedField ? (
                  <p className="text-xs text-[var(--text-muted)]">{t('templates.studio.selectFieldHint')}</p>
                ) : (
                  <div className="space-y-3">
                    <div className="space-y-1">
                      <Label>Token</Label>
                      <Input
                        value={selectedField.token}
                        onChange={(e) => updateSelectedField({ token: e.target.value })}
                        className="h-8 font-mono text-xs"
                        disabled={!canManage}
                      />
                    </div>

                    <div className="grid grid-cols-3 gap-2">
                      <div className="space-y-1">
                        <Label>{t('templates.studio.xPercent')}</Label>
                        <Input
                          type="number"
                          step={0.5}
                          min={0}
                          max={95}
                          value={selectedField.x}
                          onChange={(e) => updateSelectedField({ x: Number(e.target.value) || 0 })}
                          className="h-8 font-mono text-xs"
                          disabled={!canManage}
                        />
                      </div>
                      <div className="space-y-1">
                        <Label>{t('templates.studio.yPercent')}</Label>
                        <Input
                          type="number"
                          step={0.5}
                          min={0}
                          max={94}
                          value={selectedField.y}
                          onChange={(e) => updateSelectedField({ y: Number(e.target.value) || 0 })}
                          className="h-8 font-mono text-xs"
                          disabled={!canManage}
                        />
                      </div>
                      <div className="space-y-1">
                        <Label>{t('templates.studio.widthPercent')}</Label>
                        <Input
                          type="number"
                          step={1}
                          min={5}
                          max={100}
                          value={selectedField.width}
                          onChange={(e) => updateSelectedField({ width: Number(e.target.value) || 20 })}
                          className="h-8 font-mono text-xs"
                          disabled={!canManage}
                        />
                      </div>
                    </div>

                    <div className="grid grid-cols-2 gap-2">
                      <div className="space-y-1">
                        <Label>{t('templates.studio.fontSize')}</Label>
                        <Input
                          type="number"
                          min={8}
                          max={72}
                          value={selectedField.fontSize}
                          onChange={(e) => updateSelectedField({ fontSize: Number(e.target.value) || 14 })}
                          className="h-8 font-mono text-xs"
                          disabled={!canManage}
                        />
                      </div>
                      <div className="space-y-1">
                        <Label>{t('templates.studio.fontWeight')}</Label>
                        <Select
                          value={selectedField.fontWeight}
                          onChange={(e) =>
                            updateSelectedField({
                              fontWeight: e.target.value as TemplateOverlayField['fontWeight'],
                            })
                          }
                          className="h-8 text-xs"
                          disabled={!canManage}
                        >
                          <option value="normal">Normal</option>
                          <option value="semibold">Semibold</option>
                          <option value="bold">Bold</option>
                        </Select>
                      </div>
                    </div>

                    <div className="grid grid-cols-2 gap-2">
                      <div className="space-y-1">
                        <Label>{t('templates.studio.textAlign')}</Label>
                        <Select
                          value={selectedField.textAlign}
                          onChange={(e) =>
                            updateSelectedField({
                              textAlign: e.target.value as TemplateOverlayField['textAlign'],
                            })
                          }
                          className="h-8 text-xs"
                          disabled={!canManage}
                        >
                          <option value="left">Left</option>
                          <option value="center">Center</option>
                          <option value="right">Right</option>
                        </Select>
                      </div>
                      <div className="space-y-1">
                        <Label>{t('templates.studio.color')}</Label>
                        <Input
                          type="color"
                          value={selectedField.color}
                          onChange={(e) => updateSelectedField({ color: e.target.value })}
                          className="h-8 cursor-pointer p-1"
                          disabled={!canManage}
                        />
                      </div>
                    </div>

                    {canManage && (
                      <Button
                        type="button"
                        variant="destructive"
                        size="sm"
                        className="w-full"
                        onClick={() => removeOverlayField(selectedField.id)}
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                        <span>{t('templates.studio.removeLayer')}</span>
                      </Button>
                    )}
                  </div>
                )}
              </div>

              {/* Layer List */}
              <div className="space-y-2 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-4">
                <p className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  {t('templates.studio.overlayFields')} ({overlayFields.length})
                </p>
                <div className="max-h-56 space-y-1 overflow-y-auto">
                  {overlayFields.map((field) => (
                    <button
                      key={field.id}
                      type="button"
                      onClick={() => setSelectedFieldId(field.id)}
                      className={`flex w-full items-center justify-between rounded px-2.5 py-1.5 text-left font-mono text-xs transition-colors cursor-pointer ${
                        field.id === selectedFieldId
                          ? 'bg-[var(--bg-muted)] font-semibold text-[var(--text-primary)]'
                          : 'text-[var(--text-secondary)] hover:bg-[var(--bg-subtle)]'
                      }`}
                    >
                      <span className="truncate">{field.token}</span>
                      <span className="text-[10px] text-[var(--text-muted)] tabular-nums">
                        {field.x}%, {field.y}%
                      </span>
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </div>
        </TabsContent>

        <TabsContent value="history">
          <div className="space-y-4">
            <p className="text-sm text-[var(--text-secondary)]">{t('templates.studio.historyDesc')}</p>
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
              {(versions ?? [template.latestVersion]).map((ver) => {
                const verParsed = parsePresetLayout(ver.layoutConfigJson, ver.baseStyle)
                return (
                  <div key={ver.id} className="flex flex-wrap items-center justify-between gap-3 p-4">
                    <div className="space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <Badge variant="blue" className="font-mono">
                          v{ver.versionNumber}
                        </Badge>
                        <span className="text-sm font-medium">
                          {ver.baseStyle === 'CustomUpload'
                            ? t('templates.styles.CustomUpload')
                            : t(`templates.presets.${verParsed.presetTheme}.name`)}{' '}
                          · {t(`templates.orientations.${ver.orientation}`)}
                        </span>
                      </div>
                      <p className="text-xs text-[var(--text-muted)] tabular-nums">
                        {formatDateTime(ver.createdAtUtc, locale)}
                      </p>
                    </div>
                    {canManage && (
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => {
                          applyVersionToEditor(template, ver)
                          toast.success(t('templates.studio.versionLoaded', { version: ver.versionNumber }))
                        }}
                      >
                        {t('templates.studio.loadIntoEditor')}
                      </Button>
                    )}
                  </div>
                )
              })}
            </div>
          </div>
        </TabsContent>
      </Tabs>
    </div>
  )
}
