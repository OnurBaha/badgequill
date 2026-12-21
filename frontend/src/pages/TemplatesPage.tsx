import { useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import {
  AlertTriangle,
  ArrowUpRight,
  LayoutTemplate,
  Loader2,
  Plus,
  Trash2,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiRequest } from '@/lib/api'
import { formatDate } from '@/lib/utils'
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

export function TemplatesPage() {
  const { user } = useAuth()
  const { t, locale } = useI18n()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [categoryFilter, setCategoryFilter] = useState<string>('')
  const [createOpen, setCreateOpen] = useState(false)

  const canManage = user?.role === 'OrgAdmin' || user?.role === 'Approver'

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
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      name: '',
      category: 'Certificate',
      orientation: 'Landscape',
      baseStyle: 'ModernMinimal',
      defaultValidityDays: '',
      primarySignerId: '',
    },
  })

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
          : JSON.stringify({ accentColor: '#0F172A', showQr: true, showFingerprint: true })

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
          schemaFieldsJson: '[]',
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

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{t('templates.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('templates.subtitle')}</p>
        </div>
        {canManage && (
          <Button size="sm" onClick={() => setCreateOpen(true)}>
            <Plus className="h-4 w-4" />
            <span>{t('templates.newTemplate')}</span>
          </Button>
        )}
      </div>

      {/* Category filter strip */}
      <div className="flex flex-wrap items-center gap-1.5 border-b border-[var(--border-hairline)] pb-4">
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

      {isLoading && (
        <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Skeleton key={idx} className="h-44 w-full" />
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
        <div className="flex flex-col items-center justify-center gap-3 rounded-lg border border-dashed border-[var(--border-hairline)] py-16 text-center">
          <LayoutTemplate className="h-8 w-8 text-[var(--text-muted)]" />
          <p className="max-w-md text-sm text-[var(--text-secondary)]">{t('templates.empty')}</p>
          {canManage && (
            <Button size="sm" onClick={() => setCreateOpen(true)}>
              <Plus className="h-4 w-4" />
              <span>{t('templates.newTemplate')}</span>
            </Button>
          )}
        </div>
      )}

      {templates && templates.length > 0 && (
        <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
          {templates.map((tpl) => (
            <article
              key={tpl.id}
              className="flex flex-col justify-between rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5 transition-colors hover:border-[var(--border-strong)]"
            >
              <div className="space-y-3">
                <div className="flex items-start justify-between gap-2">
                  <Badge variant="neutral">{t(`verify.categories.${tpl.category}`)}</Badge>
                  <div className="flex items-center gap-1.5">
                    <Badge variant={tpl.isActive ? 'emerald' : 'amber'}>
                      {tpl.isActive ? t('templates.active') : t('templates.inactive')}
                    </Badge>
                    <Badge variant="blue" className="font-mono">
                      v{tpl.currentVersion}
                    </Badge>
                  </div>
                </div>

                <div>
                  <h2 className="text-sm font-semibold text-[var(--text-primary)]">{tpl.name}</h2>
                  <p className="mt-1 text-xs text-[var(--text-secondary)]">
                    {t(`templates.styles.${tpl.baseStyle}`)} · {t(`templates.orientations.${tpl.orientation}`)}
                  </p>
                </div>

                <div className="flex flex-wrap items-center justify-between gap-2 border-t border-[var(--border-hairline)] pt-3 text-xs text-[var(--text-muted)] tabular-nums">
                  <span>
                    {tpl.defaultValidityDays
                      ? t('templates.validityDays', { days: tpl.defaultValidityDays })
                      : t('templates.noDefaultValidity')}
                  </span>
                  <span>{formatDate(tpl.updatedAtUtc ?? tpl.createdAtUtc, locale)}</span>
                </div>
              </div>

              <div className="mt-4 flex items-center justify-between gap-2 pt-2">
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
                    className="h-8 w-8 text-[var(--text-muted)] hover:text-rose-600 dark:hover:text-rose-400"
                  >
                    <Trash2 className="h-4 w-4" />
                  </Button>
                )}
              </div>
            </article>
          ))}
        </div>
      )}

      {/* Create Template Dialog */}
      <Dialog open={createOpen} onOpenChange={setCreateOpen}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t('templates.createModalTitle')}</DialogTitle>
            <DialogDescription>{t('templates.createModalDesc')}</DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmit((v) => createMutation.mutate(v))} className="space-y-4">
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
                <Input id="tpl-validity" type="number" min={1} max={36500} placeholder="365" {...register('defaultValidityDays')} />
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
