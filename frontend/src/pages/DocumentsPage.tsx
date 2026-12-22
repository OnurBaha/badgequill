import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import {
  AlertTriangle,
  Archive,
  CheckCircle2,
  Download,
  ExternalLink,
  Eye,
  FileSpreadsheet,
  FileText,
  History,
  Image as ImageIcon,
  Loader2,
  Plus,
  RotateCw,
  Search,
  Upload,
  XCircle,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiDownloadBlob, apiRequest, triggerBlobDownload } from '@/lib/api'
import { formatDate, formatDateTime, humanizeKey, parseJsonSafe, toUtcIsoFromDateInput } from '@/lib/utils'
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
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { Textarea } from '@/components/ui/textarea'
import type {
  BatchRowErrorItem,
  BatchStatus,
  BatchSummaryDto,
  DocumentDetailDto,
  DocumentListItemDto,
  DocumentStatus,
  HistoricalImportCsvResultDto,
  PagedResult,
  TemplateDetailDto,
  TemplateSchemaField,
  TemplateSummaryDto,
} from '@/types/api'

type FilterTab = 'all' | 'pending' | 'issued' | 'expiring' | 'revoked' | 'rejected'

function statusBadgeVariant(status: DocumentStatus): 'emerald' | 'amber' | 'rose' | 'neutral' | 'blue' {
  switch (status) {
    case 'Issued':
      return 'emerald'
    case 'PendingApproval':
      return 'amber'
    case 'Revoked':
    case 'Rejected':
      return 'rose'
    default:
      return 'neutral'
  }
}

function batchBadgeVariant(status: BatchStatus): 'emerald' | 'amber' | 'rose' | 'blue' | 'neutral' {
  switch (status) {
    case 'Completed':
      return 'emerald'
    case 'PartiallyCompleted':
    case 'PendingApproval':
      return 'amber'
    case 'Failed':
    case 'Rejected':
      return 'rose'
    case 'Processing':
    case 'Queued':
      return 'blue'
    default:
      return 'neutral'
  }
}

export function DocumentsPage() {
  const { user } = useAuth()
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  const canApproveOrRevoke = user?.role === 'OrgAdmin' || user?.role === 'Approver'

  const [activeTab, setActiveTab] = useState<FilterTab>('all')
  const [categoryFilter, setCategoryFilter] = useState('')
  const [searchInput, setSearchInput] = useState('')
  const [debouncedSearch, setDebouncedSearch] = useState('')
  const [page, setPage] = useState(1)

  // Dialog states
  const [issueOpen, setIssueOpen] = useState(false)
  const [batchOpen, setBatchOpen] = useState(false)
  const [historicalOpen, setHistoricalOpen] = useState(false)
  const [histTemplateId, setHistTemplateId] = useState('')
  const [histTitle, setHistTitle] = useState('')
  const [histRecipient, setHistRecipient] = useState('')
  const [histEmail, setHistEmail] = useState('')
  const [histIssuedDate, setHistIssuedDate] = useState('')
  const [histExpiryDate, setHistExpiryDate] = useState('')
  const [histLegacyCode, setHistLegacyCode] = useState('')
  const [histCsvFile, setHistCsvFile] = useState<File | null>(null)
  const [histCsvResult, setHistCsvResult] = useState<HistoricalImportCsvResultDto | null>(null)
  const [detailId, setDetailId] = useState<string | null>(null)
  const [reasonTarget, setReasonTarget] = useState<{ id: string; mode: 'reject' | 'revoke'; code: string } | null>(null)
  const [reasonText, setReasonText] = useState('')
  const [renewTarget, setRenewTarget] = useState<DocumentListItemDto | null>(null)
  const [renewExpiry, setRenewExpiry] = useState('')
  const [renewTitle, setRenewTitle] = useState('')
  const [downloadingKey, setDownloadingKey] = useState<string | null>(null)

  // Issue single custom metadata
  const [selectedTemplateId, setSelectedTemplateId] = useState('')
  const [customMeta, setCustomMeta] = useState<Record<string, string>>({})
  const [saveAsDraft, setSaveAsDraft] = useState(false)

  // Bulk CSV form
  const [batchTemplateId, setBatchTemplateId] = useState('')
  const [batchName, setBatchName] = useState('')
  const [csvFile, setCsvFile] = useState<File | null>(null)

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim())
      setPage(1)
    }, 300)
    return () => window.clearTimeout(timer)
  }, [searchInput])

  const queryParams = useMemo(() => {
    const params = new URLSearchParams({ page: String(page), pageSize: '15' })
    if (activeTab === 'pending') params.set('status', 'PendingApproval')
    else if (activeTab === 'issued') params.set('status', 'Issued')
    else if (activeTab === 'revoked') params.set('status', 'Revoked')
    else if (activeTab === 'rejected') params.set('status', 'Rejected')
    else if (activeTab === 'expiring') params.set('expiringWithinDays', '30')

    if (categoryFilter) params.set('category', categoryFilter)
    if (debouncedSearch) params.set('search', debouncedSearch)
    return params.toString()
  }, [activeTab, categoryFilter, debouncedSearch, page])

  const { data: paged, isLoading, isError, refetch } = useQuery({
    queryKey: ['documents', queryParams],
    queryFn: () => apiRequest<PagedResult<DocumentListItemDto>>(`/api/documents?${queryParams}`),
  })

  const { data: templates } = useQuery({
    queryKey: ['templates', 'active-only'],
    queryFn: () => apiRequest<TemplateSummaryDto[]>('/api/templates?isActive=true'),
    enabled: issueOpen || batchOpen || historicalOpen,
  })

  const activeSingleTplId = selectedTemplateId || templates?.[0]?.id || ''
  const activeBatchTplId = batchTemplateId || templates?.[0]?.id || ''
  const activeHistTplId = histTemplateId || templates?.[0]?.id || ''

  const { data: selectedTemplateDetail } = useQuery({
    queryKey: ['template', activeSingleTplId],
    queryFn: () => apiRequest<TemplateDetailDto>(`/api/templates/${activeSingleTplId}`),
    enabled: issueOpen && Boolean(activeSingleTplId),
  })

  const { data: batchTemplateDetail } = useQuery({
    queryKey: ['template', activeBatchTplId],
    queryFn: () => apiRequest<TemplateDetailDto>(`/api/templates/${activeBatchTplId}`),
    enabled: batchOpen && Boolean(activeBatchTplId),
  })

  const { data: detailDoc, isLoading: detailLoading } = useQuery({
    queryKey: ['document-detail', detailId],
    queryFn: () => apiRequest<DocumentDetailDto>(`/api/documents/${detailId}`),
    enabled: Boolean(detailId),
  })

  const { data: batches } = useQuery({
    queryKey: ['document-batches'],
    queryFn: () => apiRequest<BatchSummaryDto[]>('/api/documents/batches?page=1&pageSize=10'),
    enabled: batchOpen,
    refetchInterval: (query) => {
      const list = query.state.data
      if (list?.some((b) => b.status === 'Queued' || b.status === 'Processing')) {
        return 2500
      }
      return false
    },
  })

  const singleSchemaFields = useMemo(
    () => parseJsonSafe<TemplateSchemaField[]>(selectedTemplateDetail?.latestVersion.schemaFieldsJson, []),
    [selectedTemplateDetail],
  )

  const batchSchemaFields = useMemo(
    () => parseJsonSafe<TemplateSchemaField[]>(batchTemplateDetail?.latestVersion.schemaFieldsJson, []),
    [batchTemplateDetail],
  )

  const issueSchema = useMemo(
    () =>
      z.object({
        title: z.string().trim().min(2, t('auth.validation.nameMin')).max(240),
        recipientName: z.string().trim().min(2, t('auth.validation.nameMin')).max(200),
        recipientEmail: z.string().trim(),
        expiresAt: z.string().trim(),
      }),
    [t],
  )

  type IssueFormValues = z.infer<typeof issueSchema>

  const {
    register,
    handleSubmit,
    reset: resetIssueForm,
    formState: { errors },
  } = useForm<IssueFormValues>({
    resolver: zodResolver(issueSchema),
    defaultValues: { title: '', recipientName: '', recipientEmail: '', expiresAt: '' },
  })

  const invalidateDocs = () => {
    void queryClient.invalidateQueries({ queryKey: ['documents'] })
    void queryClient.invalidateQueries({ queryKey: ['analytics', 'overview'] })
    if (detailId) {
      void queryClient.invalidateQueries({ queryKey: ['document-detail', detailId] })
    }
  }

  const issueMutation = useMutation({
    mutationFn: (values: IssueFormValues) => {
      const cleanedMeta: Record<string, string> = {}
      for (const [k, v] of Object.entries(customMeta)) {
        if (v.trim()) cleanedMeta[k] = v.trim()
      }

      return apiRequest<DocumentDetailDto>('/api/documents', {
        method: 'POST',
        body: {
          templateId: activeSingleTplId,
          title: values.title,
          recipientName: values.recipientName,
          recipientEmail: values.recipientEmail || null,
          expiresAtUtc: toUtcIsoFromDateInput(values.expiresAt) ?? null,
          metadataJson: Object.keys(cleanedMeta).length > 0 ? JSON.stringify(cleanedMeta) : '{}',
          saveAsDraft,
        },
      })
    },
    onSuccess: (created) => {
      toast.success(t('documents.issueModal.success', { code: created.documentCode }))
      setIssueOpen(false)
      resetIssueForm()
      setCustomMeta({})
      setSaveAsDraft(false)
      invalidateDocs()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    },
  })

  const approveMutation = useMutation({
    mutationFn: (docId: string) =>
      apiRequest<DocumentDetailDto>(`/api/documents/${docId}/approve`, { method: 'POST' }),
    onSuccess: () => {
      toast.success(t('documents.reasonModal.approved'))
      invalidateDocs()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    },
  })

  const reasonMutation = useMutation({
    mutationFn: (payload: { id: string; mode: 'reject' | 'revoke'; reason: string }) =>
      apiRequest<DocumentDetailDto>(`/api/documents/${payload.id}/${payload.mode}`, {
        method: 'POST',
        body: { reason: payload.reason.trim() },
      }),
    onSuccess: (_data, variables) => {
      toast.success(
        variables.mode === 'reject'
          ? t('documents.reasonModal.rejected')
          : t('documents.reasonModal.revoked'),
      )
      setReasonTarget(null)
      setReasonText('')
      invalidateDocs()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    },
  })

  const renewMutation = useMutation({
    mutationFn: () => {
      if (!renewTarget) throw new Error('No target document')
      return apiRequest<DocumentDetailDto>(`/api/documents/${renewTarget.id}/renew`, {
        method: 'POST',
        body: {
          newExpiresAtUtc: toUtcIsoFromDateInput(renewExpiry) ?? null,
          updatedTitle: renewTitle.trim() || null,
        },
      })
    },
    onSuccess: (renewed) => {
      toast.success(t('documents.renewModal.success', { code: renewed.documentCode }))
      setRenewTarget(null)
      setRenewExpiry('')
      setRenewTitle('')
      invalidateDocs()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    },
  })

  const enqueueBatchMutation = useMutation({
    mutationFn: () => {
      if (!csvFile || !activeBatchTplId) {
        throw new Error('CSV file and template are required')
      }
      const formData = new FormData()
      formData.append('TemplateId', activeBatchTplId)
      formData.append('BatchName', batchName.trim() || csvFile.name.replace(/\.csv$/i, ''))
      formData.append('CsvFile', csvFile)
      return apiRequest<BatchSummaryDto>('/api/documents/batch-csv', {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: () => {
      toast.success(t('documents.batch.enqueued'))
      setBatchName('')
      setCsvFile(null)
      void queryClient.invalidateQueries({ queryKey: ['document-batches'] })
      invalidateDocs()
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    },
  })

  const importHistoricalSingleMutation = useMutation({
    mutationFn: () =>
      apiRequest<DocumentDetailDto>('/api/documents/import-historical', {
        method: 'POST',
        body: {
          templateId: activeHistTplId,
          title: histTitle.trim(),
          recipientName: histRecipient.trim(),
          recipientEmail: histEmail.trim() || null,
          historicalIssuedAtUtc: `${histIssuedDate}T12:00:00.000Z`,
          expiresAtUtc: toUtcIsoFromDateInput(histExpiryDate) ?? null,
          legacyCode: histLegacyCode.trim() || null,
          metadataJson: null,
        },
      }),
    onSuccess: (created) => {
      toast.success(t('historical.singleSuccess', { code: created.documentCode }))
      setHistoricalOpen(false)
      setHistTitle('')
      setHistRecipient('')
      setHistEmail('')
      setHistIssuedDate('')
      setHistExpiryDate('')
      setHistLegacyCode('')
      invalidateDocs()
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad')),
  })

  const importHistoricalCsvMutation = useMutation({
    mutationFn: () => {
      if (!histCsvFile || !activeHistTplId) throw new Error('File and template required')
      const formData = new FormData()
      formData.append('TemplateId', activeHistTplId)
      formData.append('CsvFile', histCsvFile)
      return apiRequest<HistoricalImportCsvResultDto>('/api/documents/import-historical-csv', {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: (res) => {
      setHistCsvResult(res)
      toast.success(
        t('historical.csvResult', {
          imported: res.importedCount,
          total: res.totalRows,
          failed: res.failedCount,
        }),
      )
      setHistCsvFile(null)
      invalidateDocs()
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad')),
  })

  const handleDownloadSampleHistoricalCsv = () => {
    const csv = [
      'RecipientName,RecipientEmail,Title,IssuedAtUtc,ExpiresAtUtc,LegacyCode',
      'Ece Yildiz,ece@example.com,Legacy Safety Training,2022-06-15,,ARCH-2022-01',
      'Mert Can,mert@example.com,Legacy Achievement Cert,2023-09-01,,ARCH-2023-02',
    ].join('\n')
    triggerBlobDownload(
      new Blob([csv], { type: 'text/csv;charset=utf-8' }),
      `${brandConfig.codePrefix.toLowerCase()}-historical-archive-sample.csv`,
    )
  }

  const handleBinaryDownload = async (path: string, fallbackName: string, key: string) => {
    setDownloadingKey(key)
    try {
      const { blob, fileName } = await apiDownloadBlob(path, { fallbackFileName: fallbackName })
      triggerBlobDownload(blob, fileName)
    } catch (err) {
      toast.error(err instanceof ApiError ? err.message : t('documents.errorLoad'))
    } finally {
      setDownloadingKey(null)
    }
  }

  const handleDownloadSampleCsv = () => {
    const baseCols = ['RecipientName', 'RecipientEmail', 'Title', 'ExpiresAtUtc']
    const extraCols = batchSchemaFields.map((f) => f.key)
    const headers = [...baseCols, ...extraCols]
    const sampleTitle = batchTemplateDetail?.name || 'Sample Credential'
    const row1 = ['Deniz Aksoy', 'deniz@example.com', sampleTitle, '2027-12-31', ...extraCols.map(() => 'Sample')]
    const row2 = ['Mert Kaya', 'mert@example.com', sampleTitle, '2027-12-31', ...extraCols.map(() => 'Sample')]
    const csv = [headers, row1, row2]
      .map((cols) => cols.map((c) => `"${c.replace(/"/g, '""')}"`).join(','))
      .join('\n')
    triggerBlobDownload(
      new Blob([csv], { type: 'text/csv;charset=utf-8' }),
      `${brandConfig.codePrefix.toLowerCase()}-batch-sample.csv`,
    )
  }

  const filterTabs: Array<{ key: FilterTab; label: string }> = [
    { key: 'all', label: t('documents.tabs.all') },
    { key: 'pending', label: t('documents.tabs.pending') },
    { key: 'issued', label: t('documents.tabs.issued') },
    { key: 'expiring', label: t('documents.tabs.expiring') },
    { key: 'revoked', label: t('documents.tabs.revoked') },
    { key: 'rejected', label: t('documents.tabs.rejected') },
  ]

  const detailMeta = detailDoc ? parseJsonSafe<Record<string, unknown>>(detailDoc.metadataJson, {}) : {}

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">{t('documents.title')}</h1>
          <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('documents.subtitle')}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {canApproveOrRevoke && (
            <Button variant="outline" size="sm" onClick={() => setHistoricalOpen(true)}>
              <History className="h-4 w-4" />
              <span>{t('historical.button')}</span>
            </Button>
          )}
          <Button variant="outline" size="sm" onClick={() => setBatchOpen(true)}>
            <FileSpreadsheet className="h-4 w-4" />
            <span>{t('documents.bulkCsv')}</span>
          </Button>
          <Button size="sm" onClick={() => setIssueOpen(true)}>
            <Plus className="h-4 w-4" />
            <span>{t('documents.issueSingle')}</span>
          </Button>
        </div>
      </div>

      {/* Filter Tabs */}
      <div className="flex items-center gap-1 overflow-x-auto border-b border-[var(--border-hairline)]">
        {filterTabs.map((tab) => (
          <button
            key={tab.key}
            type="button"
            onClick={() => {
              setActiveTab(tab.key)
              setPage(1)
            }}
            className={`shrink-0 border-b-2 px-3 py-2 text-sm font-medium transition-colors cursor-pointer ${
              activeTab === tab.key
                ? 'border-[var(--text-primary)] text-[var(--text-primary)]'
                : 'border-transparent text-[var(--text-secondary)] hover:text-[var(--text-primary)]'
            }`}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {/* Search & Category Controls */}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
        <div className="relative flex-1">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
          <Input
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder={t('documents.searchPlaceholder')}
            className="pl-9"
          />
        </div>
        <Select
          value={categoryFilter}
          onChange={(e) => {
            setCategoryFilter(e.target.value)
            setPage(1)
          }}
          className="sm:w-56"
        >
          <option value="">{t('documents.allCategories')}</option>
          {(['Certificate', 'HrDocument', 'Authorization', 'WarrantyService'] as const).map((cat) => (
            <option key={cat} value={cat}>
              {t(`verify.categories.${cat}`)}
            </option>
          ))}
        </Select>
      </div>

      {/* Loading / Error / Table */}
      {isLoading && (
        <div className="space-y-2">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Skeleton key={idx} className="h-14 w-full" />
          ))}
        </div>
      )}

      {isError && (
        <div className="flex items-center justify-between rounded-lg border border-rose-200 bg-rose-50/70 p-4 text-sm text-rose-800 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
          <span className="flex items-center gap-2">
            <AlertTriangle className="h-4 w-4" />
            {t('documents.errorLoad')}
          </span>
          <Button variant="outline" size="sm" onClick={() => void refetch()}>
            {t('common.retry')}
          </Button>
        </div>
      )}

      {paged && paged.items.length === 0 && (
        <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-14 text-center text-sm text-[var(--text-muted)]">
          {t('documents.empty')}
        </div>
      )}

      {paged && paged.items.length > 0 && (
        <>
          <div className="overflow-x-auto rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
            <table className="w-full min-w-[760px] text-left text-sm">
              <thead className="border-b border-[var(--border-hairline)] bg-[var(--bg-subtle)] text-xs font-medium text-[var(--text-muted)]">
                <tr>
                  <th className="px-4 py-3">{t('documents.columns.code')}</th>
                  <th className="px-4 py-3">{t('documents.columns.document')}</th>
                  <th className="px-4 py-3">{t('documents.columns.category')}</th>
                  <th className="px-4 py-3">{t('documents.columns.status')}</th>
                  <th className="px-4 py-3">{t('documents.columns.dates')}</th>
                  <th className="px-4 py-3 text-right">{t('documents.columns.actions')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border-hairline)]">
                {paged.items.map((doc) => (
                  <tr key={doc.id} className="transition-colors hover:bg-[var(--bg-subtle)]/60">
                    <td className="px-4 py-3 font-mono text-xs font-medium text-[var(--text-primary)] whitespace-nowrap">
                      {doc.documentCode}
                    </td>
                    <td className="px-4 py-3">
                      <p className="font-medium text-[var(--text-primary)]">{doc.title}</p>
                      <p className="text-xs text-[var(--text-secondary)]">
                        {doc.recipientName}
                        {doc.recipientEmail ? ` · ${doc.recipientEmail}` : ''}
                      </p>
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap">
                      <Badge variant="neutral">{t(`verify.categories.${doc.category}`)}</Badge>
                    </td>
                    <td className="px-4 py-3 whitespace-nowrap">
                      <Badge variant={statusBadgeVariant(doc.status)}>{t(`documents.status.${doc.status}`)}</Badge>
                    </td>
                    <td className="px-4 py-3 text-xs text-[var(--text-secondary)] tabular-nums whitespace-nowrap">
                      <div>{formatDate(doc.issuedAtUtc ?? doc.createdAtUtc, locale)}</div>
                      {doc.expiresAtUtc && (
                        <div className="text-[var(--text-muted)]">→ {formatDate(doc.expiresAtUtc, locale)}</div>
                      )}
                    </td>
                    <td className="px-4 py-3 text-right whitespace-nowrap">
                      <div className="inline-flex items-center gap-1">
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon"
                          className="h-8 w-8"
                          title={t('documents.actions.details')}
                          onClick={() => setDetailId(doc.id)}
                        >
                          <Eye className="h-3.5 w-3.5" />
                        </Button>

                        {doc.status === 'PendingApproval' && canApproveOrRevoke && (
                          <>
                            <Button
                              type="button"
                              variant="ghost"
                              size="icon"
                              className="h-8 w-8 text-emerald-600 dark:text-emerald-400"
                              title={t('documents.actions.approve')}
                              onClick={() => approveMutation.mutate(doc.id)}
                              disabled={approveMutation.isPending}
                            >
                              <CheckCircle2 className="h-4 w-4" />
                            </Button>
                            <Button
                              type="button"
                              variant="ghost"
                              size="icon"
                              className="h-8 w-8 text-rose-600 dark:text-rose-400"
                              title={t('documents.actions.reject')}
                              onClick={() => setReasonTarget({ id: doc.id, mode: 'reject', code: doc.documentCode })}
                            >
                              <XCircle className="h-4 w-4" />
                            </Button>
                          </>
                        )}

                        {doc.status === 'Issued' && (
                          <>
                            <Button
                              type="button"
                              variant="ghost"
                              size="icon"
                              className="h-8 w-8"
                              title={t('documents.actions.pdf')}
                              disabled={downloadingKey === `pdf-${doc.id}`}
                              onClick={() =>
                                void handleBinaryDownload(
                                  `/api/documents/${doc.id}/pdf`,
                                  `${doc.documentCode}.pdf`,
                                  `pdf-${doc.id}`,
                                )
                              }
                            >
                              {downloadingKey === `pdf-${doc.id}` ? (
                                <Loader2 className="h-3.5 w-3.5 animate-spin" />
                              ) : (
                                <FileText className="h-3.5 w-3.5" />
                              )}
                            </Button>
                            <Button
                              type="button"
                              variant="ghost"
                              size="icon"
                              className="h-8 w-8"
                              title={t('documents.actions.png')}
                              disabled={downloadingKey === `png-${doc.id}`}
                              onClick={() =>
                                void handleBinaryDownload(
                                  `/api/documents/${doc.id}/png`,
                                  `${doc.documentCode}.png`,
                                  `png-${doc.id}`,
                                )
                              }
                            >
                              {downloadingKey === `png-${doc.id}` ? (
                                <Loader2 className="h-3.5 w-3.5 animate-spin" />
                              ) : (
                                <ImageIcon className="h-3.5 w-3.5" />
                              )}
                            </Button>
                            <Button
                              type="button"
                              variant="ghost"
                              size="icon"
                              className="h-8 w-8"
                              title={t('documents.actions.renew')}
                              onClick={() => {
                                setRenewTarget(doc)
                                setRenewTitle(doc.title)
                                setRenewExpiry('')
                              }}
                            >
                              <RotateCw className="h-3.5 w-3.5" />
                            </Button>
                            {canApproveOrRevoke && (
                              <Button
                                type="button"
                                variant="ghost"
                                size="icon"
                                className="h-8 w-8 text-rose-600 dark:text-rose-400"
                                title={t('documents.actions.revoke')}
                                onClick={() => setReasonTarget({ id: doc.id, mode: 'revoke', code: doc.documentCode })}
                              >
                                <XCircle className="h-3.5 w-3.5" />
                              </Button>
                            )}
                            <Button asChild variant="ghost" size="icon" className="h-8 w-8">
                              <Link to={`/verify/${doc.documentCode}`} title={t('documents.actions.verifyPage')}>
                                <ExternalLink className="h-3.5 w-3.5" />
                              </Link>
                            </Button>
                          </>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {/* Pagination */}
          <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--text-muted)] tabular-nums">
            <span>
              {t('documents.pageInfo', {
                page: paged.page,
                total: Math.max(paged.totalPages, 1),
                count: paged.totalCount,
              })}
            </span>
            <div className="flex items-center gap-2">
              <Button
                variant="outline"
                size="sm"
                disabled={paged.page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                {t('documents.prev')}
              </Button>
              <Button
                variant="outline"
                size="sm"
                disabled={paged.page >= paged.totalPages}
                onClick={() => setPage((p) => p + 1)}
              >
                {t('documents.next')}
              </Button>
            </div>
          </div>
        </>
      )}

      {/* Single Issue Modal */}
      <Dialog open={issueOpen} onOpenChange={setIssueOpen}>
        <DialogContent className="max-h-[90vh] max-w-lg overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('documents.issueModal.title')}</DialogTitle>
            <DialogDescription>{t('documents.issueModal.subtitle')}</DialogDescription>
          </DialogHeader>

          <form onSubmit={handleSubmit((v) => issueMutation.mutate(v))} className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="issue-tpl">{t('documents.issueModal.template')}</Label>
              <Select
                id="issue-tpl"
                value={activeSingleTplId}
                onChange={(e) => {
                  setSelectedTemplateId(e.target.value)
                  setCustomMeta({})
                }}
              >
                {(templates ?? []).map((tpl) => (
                  <option key={tpl.id} value={tpl.id}>
                    {tpl.name} (v{tpl.currentVersion})
                  </option>
                ))}
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="issue-title">{t('documents.issueModal.docTitle')}</Label>
              <Input id="issue-title" {...register('title')} />
              {errors.title && <p className="text-xs text-rose-600 dark:text-rose-400">{errors.title.message}</p>}
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="issue-recipient">{t('documents.issueModal.recipientName')}</Label>
                <Input id="issue-recipient" {...register('recipientName')} />
                {errors.recipientName && (
                  <p className="text-xs text-rose-600 dark:text-rose-400">{errors.recipientName.message}</p>
                )}
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="issue-email">{t('documents.issueModal.recipientEmail')}</Label>
                <Input id="issue-email" type="email" {...register('recipientEmail')} />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="issue-expiry">{t('documents.issueModal.expiresAt')}</Label>
              <Input id="issue-expiry" type="date" {...register('expiresAt')} />
            </div>

            {singleSchemaFields.length > 0 && (
              <div className="space-y-3 border-t border-[var(--border-hairline)] pt-3">
                <p className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                  {t('documents.issueModal.customFields')}
                </p>
                <div className="grid gap-3 sm:grid-cols-2">
                  {singleSchemaFields.map((sf) => (
                    <div key={sf.key} className="space-y-1">
                      <Label htmlFor={`meta-${sf.key}`}>{sf.label}</Label>
                      <Input
                        id={`meta-${sf.key}`}
                        value={customMeta[sf.key] ?? ''}
                        onChange={(e) => setCustomMeta((prev) => ({ ...prev, [sf.key]: e.target.value }))}
                      />
                    </div>
                  ))}
                </div>
              </div>
            )}

            <div className="flex items-center justify-between border-t border-[var(--border-hairline)] pt-3">
              <Label htmlFor="issue-draft">{t('documents.issueModal.saveAsDraft')}</Label>
              <Switch id="issue-draft" checked={saveAsDraft} onCheckedChange={setSaveAsDraft} />
            </div>

            <div className="flex justify-end gap-2 pt-2">
              <Button type="button" variant="outline" onClick={() => setIssueOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button type="submit" disabled={issueMutation.isPending || !activeSingleTplId}>
                {issueMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('documents.issueModal.submit')}</span>
              </Button>
            </div>
          </form>
        </DialogContent>
      </Dialog>

      {/* Reject / Revoke Reason Modal */}
      <Dialog open={Boolean(reasonTarget)} onOpenChange={(o) => !o && setReasonTarget(null)}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>
              {reasonTarget?.mode === 'reject'
                ? t('documents.reasonModal.rejectTitle')
                : t('documents.reasonModal.revokeTitle')}
            </DialogTitle>
            <DialogDescription>
              {reasonTarget?.mode === 'reject'
                ? t('documents.reasonModal.rejectDesc')
                : t('documents.reasonModal.revokeDesc')}
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="reason-input">{t('documents.reasonModal.reasonLabel')}</Label>
              <Textarea
                id="reason-input"
                value={reasonText}
                onChange={(e) => setReasonText(e.target.value)}
                placeholder={t('documents.reasonModal.reasonPlaceholder')}
              />
            </div>

            <div className="flex justify-end gap-2">
              <Button type="button" variant="outline" onClick={() => setReasonTarget(null)}>
                {t('common.cancel')}
              </Button>
              <Button
                type="button"
                variant="destructive"
                disabled={reasonText.trim().length < 3 || reasonMutation.isPending}
                onClick={() => {
                  if (!reasonTarget) return
                  reasonMutation.mutate({ id: reasonTarget.id, mode: reasonTarget.mode, reason: reasonText })
                }}
              >
                {reasonMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>
                  {reasonTarget?.mode === 'reject'
                    ? t('documents.reasonModal.confirmReject')
                    : t('documents.reasonModal.confirmRevoke')}
                </span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* Renew Document Modal */}
      <Dialog open={Boolean(renewTarget)} onOpenChange={(o) => !o && setRenewTarget(null)}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('documents.renewModal.title')}</DialogTitle>
            <DialogDescription>{t('documents.renewModal.subtitle')}</DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="renew-title">{t('documents.renewModal.updatedTitle')}</Label>
              <Input id="renew-title" value={renewTitle} onChange={(e) => setRenewTitle(e.target.value)} />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="renew-expiry">{t('documents.renewModal.newExpiry')}</Label>
              <Input id="renew-expiry" type="date" value={renewExpiry} onChange={(e) => setRenewExpiry(e.target.value)} />
            </div>

            <div className="flex justify-end gap-2">
              <Button type="button" variant="outline" onClick={() => setRenewTarget(null)}>
                {t('common.cancel')}
              </Button>
              <Button type="button" disabled={renewMutation.isPending} onClick={() => renewMutation.mutate()}>
                {renewMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('documents.renewModal.confirm')}</span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* Document Detail Dialog */}
      <Dialog open={Boolean(detailId)} onOpenChange={(o) => !o && setDetailId(null)}>
        <DialogContent className="max-h-[90vh] max-w-xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('documents.detailTitle')}</DialogTitle>
            {detailDoc && <DialogDescription className="font-mono">{detailDoc.documentCode}</DialogDescription>}
          </DialogHeader>

          {detailLoading && <Skeleton className="h-48 w-full" />}

          {detailDoc && (
            <div className="space-y-4 text-sm">
              <div className="flex flex-wrap items-center gap-2">
                <Badge variant={statusBadgeVariant(detailDoc.status)}>
                  {t(`documents.status.${detailDoc.status}`)}
                </Badge>
                <Badge variant="neutral">{t(`verify.categories.${detailDoc.category}`)}</Badge>
                <span className="ml-auto text-xs text-[var(--text-muted)] tabular-nums">
                  {t('dashboard.scansCount', { count: detailDoc.humanVerificationCount })}
                </span>
              </div>

              <div className="space-y-1">
                <h3 className="font-semibold text-[var(--text-primary)]">{detailDoc.title}</h3>
                <p className="text-xs text-[var(--text-secondary)]">
                  {detailDoc.recipientName}
                  {detailDoc.recipientEmail ? ` · ${detailDoc.recipientEmail}` : ''}
                </p>
              </div>

              <dl className="grid grid-cols-2 gap-3 border-y border-[var(--border-hairline)] py-3 text-xs">
                <div>
                  <dt className="text-[var(--text-muted)]">{t('verify.fields.issuedAt')}</dt>
                  <dd className="mt-0.5 font-medium tabular-nums">{formatDateTime(detailDoc.issuedAtUtc, locale)}</dd>
                </div>
                <div>
                  <dt className="text-[var(--text-muted)]">{t('verify.fields.expiresAt')}</dt>
                  <dd className="mt-0.5 font-medium tabular-nums">
                    {detailDoc.expiresAtUtc ? formatDate(detailDoc.expiresAtUtc, locale) : t('common.noExpiration')}
                  </dd>
                </div>
              </dl>

              {detailDoc.revocationReason && (
                <div className="rounded-md border border-rose-200 bg-rose-50/70 p-3 text-xs text-rose-900 dark:border-rose-900/60 dark:bg-rose-950/40 dark:text-rose-200">
                  {detailDoc.revocationReason}
                </div>
              )}

              {detailDoc.rejectionReason && (
                <div className="rounded-md border border-amber-200 bg-amber-50/70 p-3 text-xs text-amber-900 dark:border-amber-900/60 dark:bg-amber-950/40 dark:text-amber-200">
                  {detailDoc.rejectionReason}
                </div>
              )}

              {Object.keys(detailMeta).length > 0 && (
                <div className="grid grid-cols-2 gap-2 text-xs">
                  {Object.entries(detailMeta).map(([k, v]) => (
                    <div key={k} className="rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-2">
                      <p className="text-[11px] text-[var(--text-muted)]">{humanizeKey(k)}</p>
                      <p className="mt-0.5 font-medium">{typeof v === 'object' ? JSON.stringify(v) : String(v)}</p>
                    </div>
                  ))}
                </div>
              )}

              {detailDoc.payloadSha256 && (
                <div className="space-y-1 rounded border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 font-mono text-[11px]">
                  <p className="text-[var(--text-muted)]">SHA-256</p>
                  <p className="break-all text-[var(--text-primary)]">{detailDoc.payloadSha256}</p>
                  {detailDoc.signingKeyId && (
                    <p className="pt-1 text-[var(--text-muted)]">Key ID: {detailDoc.signingKeyId}</p>
                  )}
                </div>
              )}

              <div className="flex flex-wrap justify-end gap-2 pt-2">
                {detailDoc.status === 'Issued' && (
                  <Button asChild size="sm" variant="outline">
                    <Link to={`/verify/${detailDoc.documentCode}`}>
                      <ExternalLink className="h-3.5 w-3.5" />
                      <span>{t('documents.actions.verifyPage')}</span>
                    </Link>
                  </Button>
                )}
              </div>
            </div>
          )}
        </DialogContent>
      </Dialog>

      {/* Async Bulk CSV Wizard Modal */}
      <Dialog open={batchOpen} onOpenChange={setBatchOpen}>
        <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('documents.batch.title')}</DialogTitle>
            <DialogDescription>{t('documents.batch.subtitle')}</DialogDescription>
          </DialogHeader>

          <div className="space-y-6">
            <div className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4">
              <div className="grid gap-3 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="batch-tpl">{t('documents.issueModal.template')}</Label>
                  <Select
                    id="batch-tpl"
                    value={activeBatchTplId}
                    onChange={(e) => setBatchTemplateId(e.target.value)}
                  >
                    {(templates ?? []).map((tpl) => (
                      <option key={tpl.id} value={tpl.id}>
                        {tpl.name} (v{tpl.currentVersion})
                      </option>
                    ))}
                  </Select>
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="batch-name">{t('documents.batch.batchName')}</Label>
                  <Input
                    id="batch-name"
                    value={batchName}
                    onChange={(e) => setBatchName(e.target.value)}
                    placeholder={t('documents.batch.batchNamePlaceholder')}
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="batch-csv-file">{t('documents.batch.csvFile')}</Label>
                <Input
                  id="batch-csv-file"
                  type="file"
                  accept=".csv,text/csv"
                  onChange={(e) => setCsvFile(e.target.files?.[0] ?? null)}
                />
              </div>

              <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                <Button type="button" variant="outline" size="sm" onClick={handleDownloadSampleCsv}>
                  <Download className="h-3.5 w-3.5" />
                  <span>{t('documents.batch.downloadSample')}</span>
                </Button>
                <Button
                  type="button"
                  size="sm"
                  disabled={!csvFile || !activeBatchTplId || enqueueBatchMutation.isPending}
                  onClick={() => enqueueBatchMutation.mutate()}
                >
                  {enqueueBatchMutation.isPending ? (
                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                  ) : (
                    <Upload className="h-3.5 w-3.5" />
                  )}
                  <span>{t('documents.batch.enqueue')}</span>
                </Button>
              </div>
            </div>

            {/* Live Batch Progress Tracker */}
            <div className="space-y-3">
              <h3 className="text-xs font-semibold uppercase tracking-wider text-[var(--text-muted)]">
                {t('documents.batch.recentTitle')}
              </h3>

              {!batches || batches.length === 0 ? (
                <p className="text-sm text-[var(--text-muted)]">{t('documents.batch.recentEmpty')}</p>
              ) : (
                <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)]">
                  {batches.map((b) => {
                    const pct = b.totalCount > 0 ? Math.round((b.processedCount / b.totalCount) * 100) : 0
                    const rowErrors = parseJsonSafe<BatchRowErrorItem[]>(b.errorSummaryJson, [])
                    const canDownloadZip = b.successCount > 0 && (b.status === 'Completed' || b.status === 'PartiallyCompleted')

                    return (
                      <div key={b.id} className="space-y-2 p-3.5 text-xs">
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <div>
                            <p className="text-sm font-medium text-[var(--text-primary)]">{b.batchName}</p>
                            <p className="text-[var(--text-muted)] tabular-nums">
                              {formatDateTime(b.createdAtUtc, locale)}
                            </p>
                          </div>
                          <div className="flex items-center gap-2">
                            <Badge variant={batchBadgeVariant(b.status)}>
                              {t(`documents.batch.statuses.${b.status}`)}
                            </Badge>
                            {canDownloadZip && (
                              <Button
                                type="button"
                                size="sm"
                                variant="outline"
                                disabled={downloadingKey === `zip-${b.id}`}
                                onClick={() =>
                                  void handleBinaryDownload(
                                    `/api/documents/batches/${b.id}/zip`,
                                    `${b.batchName}.zip`,
                                    `zip-${b.id}`,
                                  )
                                }
                              >
                                {downloadingKey === `zip-${b.id}` ? (
                                  <Loader2 className="h-3.5 w-3.5 animate-spin" />
                                ) : (
                                  <Archive className="h-3.5 w-3.5" />
                                )}
                                <span>{t('documents.batch.downloadZip')}</span>
                              </Button>
                            )}
                          </div>
                        </div>

                        <div className="space-y-1">
                          <div className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--bg-muted)]">
                            <div
                              className="h-full rounded-full bg-slate-900 transition-all dark:bg-slate-200"
                              style={{ width: `${pct}%` }}
                            />
                          </div>
                          <p className="text-[var(--text-secondary)] tabular-nums">
                            {t('documents.batch.progress', {
                              processed: b.processedCount,
                              total: b.totalCount,
                              success: b.successCount,
                              failed: b.failedCount,
                            })}
                          </p>
                        </div>

                        {rowErrors.length > 0 && (
                          <details className="rounded border border-rose-200/70 bg-rose-50/50 p-2 dark:border-rose-900/50 dark:bg-rose-950/30">
                            <summary className="cursor-pointer font-medium text-rose-700 dark:text-rose-300">
                              {t('documents.batch.rowErrors')} ({rowErrors.length})
                            </summary>
                            <ul className="mt-1.5 space-y-1 font-mono text-[11px] text-rose-800 dark:text-rose-200">
                              {rowErrors.slice(0, 10).map((err, i) => (
                                <li key={`${err.rowNumber}-${i}`}>
                                  #{err.rowNumber}: {err.error}
                                </li>
                              ))}
                            </ul>
                          </details>
                        )}
                      </div>
                    )
                  })}
                </div>
              )}
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* Historical Archive Importer Modal */}
      <Dialog open={historicalOpen} onOpenChange={setHistoricalOpen}>
        <DialogContent className="max-h-[90vh] max-w-xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('historical.modalTitle')}</DialogTitle>
            <DialogDescription>{t('historical.modalDesc')}</DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="hist-tpl">{t('documents.issueModal.template')}</Label>
              <Select id="hist-tpl" value={activeHistTplId} onChange={(e) => setHistTemplateId(e.target.value)}>
                {(templates ?? []).map((tpl) => (
                  <option key={tpl.id} value={tpl.id}>
                    {tpl.name} (v{tpl.currentVersion})
                  </option>
                ))}
              </Select>
            </div>

            <Tabs defaultValue="single">
              <TabsList>
                <TabsTrigger value="single">{t('historical.tabSingle')}</TabsTrigger>
                <TabsTrigger value="csv">{t('historical.tabCsv')}</TabsTrigger>
              </TabsList>

              <TabsContent value="single">
                <form
                  onSubmit={(e) => {
                    e.preventDefault()
                    importHistoricalSingleMutation.mutate()
                  }}
                  className="space-y-3"
                >
                  <div className="space-y-1.5">
                    <Label htmlFor="hist-title">{t('documents.issueModal.docTitle')}</Label>
                    <Input id="hist-title" value={histTitle} onChange={(e) => setHistTitle(e.target.value)} required />
                  </div>
                  <div className="grid gap-3 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label htmlFor="hist-rec">{t('documents.issueModal.recipientName')}</Label>
                      <Input
                        id="hist-rec"
                        value={histRecipient}
                        onChange={(e) => setHistRecipient(e.target.value)}
                        required
                      />
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor="hist-email">{t('documents.issueModal.recipientEmail')}</Label>
                      <Input
                        id="hist-email"
                        type="email"
                        value={histEmail}
                        onChange={(e) => setHistEmail(e.target.value)}
                      />
                    </div>
                  </div>
                  <div className="grid gap-3 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label htmlFor="hist-issued">{t('historical.issuedAt')}</Label>
                      <Input
                        id="hist-issued"
                        type="date"
                        value={histIssuedDate}
                        onChange={(e) => setHistIssuedDate(e.target.value)}
                        required
                      />
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor="hist-exp">{t('documents.issueModal.expiresAt')}</Label>
                      <Input
                        id="hist-exp"
                        type="date"
                        value={histExpiryDate}
                        onChange={(e) => setHistExpiryDate(e.target.value)}
                      />
                    </div>
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="hist-legacy">{t('historical.legacyCode')}</Label>
                    <Input
                      id="hist-legacy"
                      value={histLegacyCode}
                      onChange={(e) => setHistLegacyCode(e.target.value)}
                      className="font-mono"
                    />
                  </div>
                  <div className="flex justify-end gap-2 pt-2">
                    <Button type="button" variant="outline" onClick={() => setHistoricalOpen(false)}>
                      {t('common.cancel')}
                    </Button>
                    <Button
                      type="submit"
                      disabled={
                        !activeHistTplId ||
                        !histTitle.trim() ||
                        !histRecipient.trim() ||
                        !histIssuedDate ||
                        importHistoricalSingleMutation.isPending
                      }
                    >
                      {importHistoricalSingleMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                      <span>{t('historical.submitSingle')}</span>
                    </Button>
                  </div>
                </form>
              </TabsContent>

              <TabsContent value="csv" className="space-y-4">
                <p className="text-xs text-[var(--text-secondary)]">{t('historical.csvHint')}</p>
                <Input
                  type="file"
                  accept=".csv,text/csv"
                  onChange={(e) => setHistCsvFile(e.target.files?.[0] ?? null)}
                />
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Button type="button" variant="outline" size="sm" onClick={handleDownloadSampleHistoricalCsv}>
                    <Download className="h-3.5 w-3.5" />
                    <span>{t('historical.downloadSample')}</span>
                  </Button>
                  <Button
                    type="button"
                    size="sm"
                    disabled={!histCsvFile || !activeHistTplId || importHistoricalCsvMutation.isPending}
                    onClick={() => importHistoricalCsvMutation.mutate()}
                  >
                    {importHistoricalCsvMutation.isPending ? (
                      <Loader2 className="h-3.5 w-3.5 animate-spin" />
                    ) : (
                      <Upload className="h-3.5 w-3.5" />
                    )}
                    <span>{t('historical.submitCsv')}</span>
                  </Button>
                </div>

                {histCsvResult && (
                  <div className="space-y-2 rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 text-xs">
                    <p className="font-medium">
                      {t('historical.csvResult', {
                        imported: histCsvResult.importedCount,
                        total: histCsvResult.totalRows,
                        failed: histCsvResult.failedCount,
                      })}
                    </p>
                    {histCsvResult.errors.length > 0 && (
                      <ul className="space-y-1 font-mono text-[11px] text-rose-600 dark:text-rose-400">
                        {histCsvResult.errors.slice(0, 8).map((e, idx) => (
                          <li key={idx}>
                            #{e.rowNumber}: {e.error}
                          </li>
                        ))}
                      </ul>
                    )}
                  </div>
                )}
              </TabsContent>
            </Tabs>
          </div>
        </DialogContent>
      </Dialog>
    </div>
  )
}
