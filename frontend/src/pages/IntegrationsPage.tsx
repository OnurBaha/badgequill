import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Activity,
  AlertTriangle,
  Code2,
  Copy,
  KeyRound,
  Loader2,
  Plus,
  Send,
  Trash2,
  Webhook,
  XCircle,
} from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiRequest } from '@/lib/api'
import { formatDate, formatDateTime, toUtcIsoFromDateInput } from '@/lib/utils'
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
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import type {
  ApiKeyDto,
  CreatedApiKeyResponse,
  CreatedWebhookEndpointResponse,
  WebhookDeliveryDto,
  WebhookDeliveryStatus,
  WebhookEndpointDto,
} from '@/types/api'

const API_SCOPES = ['documents:read', 'documents:write'] as const

const WEBHOOK_EVENTS = [
  'document.issued',
  'document.revoked',
  'document.renewed',
  'document.expiring_soon',
  'document.verified',
] as const

function deliveryBadge(status: WebhookDeliveryStatus): 'emerald' | 'amber' | 'rose' | 'blue' {
  switch (status) {
    case 'Delivered':
      return 'emerald'
    case 'Retrying':
      return 'amber'
    case 'DeadLetter':
      return 'rose'
    default:
      return 'blue'
  }
}

export function IntegrationsPage() {
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  // API Keys state
  const [createKeyOpen, setCreateKeyOpen] = useState(false)
  const [keyName, setKeyName] = useState('')
  const [selectedScopes, setSelectedScopes] = useState<string[]>(['documents:read', 'documents:write'])
  const [keyExpires, setKeyExpires] = useState('')
  const [revealedKey, setRevealedKey] = useState<string | null>(null)

  // Webhooks state
  const [createHookOpen, setCreateHookOpen] = useState(false)
  const [hookUrl, setHookUrl] = useState('')
  const [selectedEvents, setSelectedEvents] = useState<string[]>(['document.issued', 'document.revoked'])
  const [hookActive, setHookActive] = useState(true)
  const [revealedSecret, setRevealedSecret] = useState<string | null>(null)
  const [deliveriesWebhookId, setDeliveriesWebhookId] = useState<string | null>(null)
  const [testingHookId, setTestingHookId] = useState<string | null>(null)
  const [snippetLang, setSnippetLang] = useState<'curl' | 'csharp' | 'js'>('curl')

  const { data: apiKeys, isLoading: keysLoading } = useQuery({
    queryKey: ['integrations', 'api-keys'],
    queryFn: () => apiRequest<ApiKeyDto[]>('/api/integrations/api-keys'),
  })

  const { data: webhooks, isLoading: hooksLoading } = useQuery({
    queryKey: ['integrations', 'webhooks'],
    queryFn: () => apiRequest<WebhookEndpointDto[]>('/api/integrations/webhooks'),
  })

  const { data: deliveries, isLoading: deliveriesLoading } = useQuery({
    queryKey: ['integrations', 'deliveries', deliveriesWebhookId],
    queryFn: () =>
      apiRequest<WebhookDeliveryDto[]>(`/api/integrations/webhooks/${deliveriesWebhookId}/deliveries?page=1&pageSize=25`),
    enabled: Boolean(deliveriesWebhookId),
  })

  const copyText = async (value: string) => {
    try {
      await navigator.clipboard.writeText(value)
      toast.success(t('common.copied'))
    } catch {
      toast.error(t('verify.errorFetch'))
    }
  }

  const createKeyMutation = useMutation({
    mutationFn: () =>
      apiRequest<CreatedApiKeyResponse>('/api/integrations/api-keys', {
        method: 'POST',
        body: {
          name: keyName.trim(),
          scopes: selectedScopes,
          expiresAtUtc: toUtcIsoFromDateInput(keyExpires) ?? null,
        },
      }),
    onSuccess: (res) => {
      setCreateKeyOpen(false)
      setKeyName('')
      setKeyExpires('')
      setRevealedKey(res.plainTextKey)
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'api-keys'] })
    },
    onError: (err) => {
      toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch'))
    },
  })

  const revokeKeyMutation = useMutation({
    mutationFn: (id: string) =>
      apiRequest<ApiKeyDto>(`/api/integrations/api-keys/${id}/revoke`, { method: 'POST' }),
    onSuccess: () => {
      toast.success(t('integrations.apiKeys.revokedToast'))
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'api-keys'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const deleteKeyMutation = useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/api/integrations/api-keys/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      toast.success(t('integrations.apiKeys.deletedToast'))
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'api-keys'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const createHookMutation = useMutation({
    mutationFn: () =>
      apiRequest<CreatedWebhookEndpointResponse>('/api/integrations/webhooks', {
        method: 'POST',
        body: {
          url: hookUrl.trim(),
          subscribedEvents: selectedEvents,
          isActive: hookActive,
        },
      }),
    onSuccess: (res) => {
      setCreateHookOpen(false)
      setHookUrl('')
      setRevealedSecret(res.signingSecret)
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'webhooks'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const toggleHookMutation = useMutation({
    mutationFn: (hook: WebhookEndpointDto) =>
      apiRequest<WebhookEndpointDto>(`/api/integrations/webhooks/${hook.id}`, {
        method: 'PUT',
        body: {
          url: hook.url,
          subscribedEvents: hook.subscribedEvents,
          isActive: !hook.isActive,
        },
      }),
    onSuccess: () => {
      toast.success(t('integrations.webhooks.updatedToast'))
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'webhooks'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const deleteHookMutation = useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/api/integrations/webhooks/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      toast.success(t('integrations.webhooks.deletedToast'))
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'webhooks'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const testHookMutation = useMutation({
    mutationFn: (id: string) =>
      apiRequest<WebhookDeliveryDto>(`/api/integrations/webhooks/${id}/test`, { method: 'POST' }),
    onMutate: (id) => setTestingHookId(id),
    onSuccess: (res) => {
      toast.success(t('integrations.webhooks.testQueued', { status: res.status }))
      void queryClient.invalidateQueries({ queryKey: ['integrations', 'deliveries', res.webhookEndpointId] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
    onSettled: () => setTestingHookId(null),
  })

  const toggleSelection = (list: string[], value: string, setter: (v: string[]) => void) => {
    if (list.includes(value)) {
      if (list.length > 1) setter(list.filter((item) => item !== value))
    } else {
      setter([...list, value])
    }
  }

  const externalEndpoint = `${brandConfig.apiBaseUrl}/api/v1/external/documents`
  const snippets: Record<'curl' | 'csharp' | 'js', string> = {
    curl: `curl -X POST "${externalEndpoint}" \\
  -H "Content-Type: application/json" \\
  -H "X-Api-Key: bq_live_YOUR_API_KEY" \\
  -d '{
    "templateId": "YOUR_TEMPLATE_GUID",
    "title": "Annual Safety Training",
    "recipientName": "Deniz Aksoy",
    "recipientEmail": "deniz@example.com",
    "metadataJson": "{\\"courseHours\\":\\"16\\"}"
  }'`,
    csharp: `using var client = new HttpClient();
client.DefaultRequestHeaders.Add("X-Api-Key", "bq_live_YOUR_API_KEY");

var response = await client.PostAsJsonAsync("${externalEndpoint}", new
{
    templateId = Guid.Parse("YOUR_TEMPLATE_GUID"),
    title = "Annual Safety Training",
    recipientName = "Deniz Aksoy",
    recipientEmail = "deniz@example.com",
    metadataJson = "{\\"courseHours\\":\\"16\\"}"
});
response.EnsureSuccessStatusCode();`,
    js: `const res = await fetch("${externalEndpoint}", {
  method: "POST",
  headers: {
    "Content-Type": "application/json",
    "X-Api-Key": "bq_live_YOUR_API_KEY"
  },
  body: JSON.stringify({
    templateId: "YOUR_TEMPLATE_GUID",
    title: "Annual Safety Training",
    recipientName: "Deniz Aksoy",
    recipientEmail: "deniz@example.com",
    metadataJson: JSON.stringify({ courseHours: "16" })
  })
});
const credential = await res.json();`,
  }

  const embedScript = `<script src="${brandConfig.apiBaseUrl}/api/public/badge/${brandConfig.sampleValidCode}.js" async></script>`

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">{t('integrations.title')}</h1>
        <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('integrations.subtitle')}</p>
      </div>

      <Tabs defaultValue="api-keys">
        <TabsList>
          <TabsTrigger value="api-keys">
            <KeyRound className="h-3.5 w-3.5" />
            <span>{t('integrations.tabs.apiKeys')}</span>
          </TabsTrigger>
          <TabsTrigger value="webhooks">
            <Webhook className="h-3.5 w-3.5" />
            <span>{t('integrations.tabs.webhooks')}</span>
          </TabsTrigger>
          <TabsTrigger value="docs">
            <Code2 className="h-3.5 w-3.5" />
            <span>{t('integrations.tabs.docs')}</span>
          </TabsTrigger>
        </TabsList>

        {/* API Keys Tab */}
        <TabsContent value="api-keys" className="space-y-4">
          <div className="flex justify-end">
            <Button size="sm" onClick={() => setCreateKeyOpen(true)}>
              <Plus className="h-4 w-4" />
              <span>{t('integrations.apiKeys.create')}</span>
            </Button>
          </div>

          {keysLoading && <Skeleton className="h-40 w-full" />}

          {apiKeys && apiKeys.length === 0 && (
            <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-12 text-center text-sm text-[var(--text-muted)]">
              {t('integrations.apiKeys.empty')}
            </div>
          )}

          {apiKeys && apiKeys.length > 0 && (
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
              {apiKeys.map((key) => (
                <div key={key.id} className="flex flex-wrap items-center justify-between gap-4 p-4">
                  <div className="space-y-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="text-sm font-medium">{key.name}</span>
                      <Badge variant={key.isRevoked ? 'rose' : 'emerald'}>
                        {key.isRevoked ? t('integrations.apiKeys.revoked') : t('integrations.apiKeys.active')}
                      </Badge>
                      <span className="font-mono text-xs text-[var(--text-muted)]">{key.keyPrefix}…</span>
                    </div>
                    <div className="flex flex-wrap items-center gap-2 text-xs text-[var(--text-secondary)]">
                      {key.scopes.map((sc) => (
                        <Badge key={sc} variant="neutral" className="font-mono text-[10px]">
                          {sc}
                        </Badge>
                      ))}
                      <span className="text-[var(--text-muted)] tabular-nums">
                        · {t('integrations.apiKeys.lastUsed')}:{' '}
                        {key.lastUsedAtUtc ? formatDateTime(key.lastUsedAtUtc, locale) : t('integrations.apiKeys.neverUsed')}
                      </span>
                      {key.expiresAtUtc && (
                        <span className="text-[var(--text-muted)] tabular-nums">
                          · {formatDate(key.expiresAtUtc, locale)}
                        </span>
                      )}
                    </div>
                  </div>

                  <div className="flex items-center gap-1.5">
                    {!key.isRevoked && (
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => revokeKeyMutation.mutate(key.id)}
                        disabled={revokeKeyMutation.isPending}
                      >
                        <XCircle className="h-3.5 w-3.5" />
                        <span>{t('integrations.apiKeys.revoke')}</span>
                      </Button>
                    )}
                    <Button
                      variant="ghost"
                      size="icon"
                      className="h-8 w-8 text-[var(--text-muted)] hover:text-rose-600"
                      onClick={() => deleteKeyMutation.mutate(key.id)}
                      aria-label={t('integrations.apiKeys.delete')}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </TabsContent>

        {/* Webhooks Tab */}
        <TabsContent value="webhooks" className="space-y-4">
          <div className="flex justify-end">
            <Button size="sm" onClick={() => setCreateHookOpen(true)}>
              <Plus className="h-4 w-4" />
              <span>{t('integrations.webhooks.create')}</span>
            </Button>
          </div>

          {hooksLoading && <Skeleton className="h-40 w-full" />}

          {webhooks && webhooks.length === 0 && (
            <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-12 text-center text-sm text-[var(--text-muted)]">
              {t('integrations.webhooks.empty')}
            </div>
          )}

          {webhooks && webhooks.length > 0 && (
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
              {webhooks.map((hook) => (
                <div key={hook.id} className="flex flex-wrap items-center justify-between gap-4 p-4">
                  <div className="min-w-0 space-y-1.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="truncate font-mono text-xs font-medium text-[var(--text-primary)]">
                        {hook.url}
                      </span>
                      <Badge variant={hook.isActive ? 'emerald' : 'neutral'}>
                        {hook.isActive ? t('templates.active') : t('templates.inactive')}
                      </Badge>
                    </div>
                    <div className="flex flex-wrap gap-1">
                      {hook.subscribedEvents.map((ev) => (
                        <Badge key={ev} variant="neutral" className="font-mono text-[10px]">
                          {ev}
                        </Badge>
                      ))}
                    </div>
                  </div>

                  <div className="flex flex-wrap items-center gap-2">
                    <Switch
                      checked={hook.isActive}
                      onCheckedChange={() => toggleHookMutation.mutate(hook)}
                      ariaLabel={hook.url}
                    />
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={testingHookId === hook.id}
                      onClick={() => testHookMutation.mutate(hook.id)}
                    >
                      {testingHookId === hook.id ? (
                        <Loader2 className="h-3.5 w-3.5 animate-spin" />
                      ) : (
                        <Send className="h-3.5 w-3.5" />
                      )}
                      <span>{t('integrations.webhooks.test')}</span>
                    </Button>
                    <Button variant="outline" size="sm" onClick={() => setDeliveriesWebhookId(hook.id)}>
                      <Activity className="h-3.5 w-3.5" />
                      <span>{t('integrations.webhooks.deliveries')}</span>
                    </Button>
                    <Button
                      variant="ghost"
                      size="icon"
                      className="h-8 w-8 text-[var(--text-muted)] hover:text-rose-600"
                      onClick={() => deleteHookMutation.mutate(hook.id)}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </TabsContent>

        {/* Quickstart & Badge Tab */}
        <TabsContent value="docs" className="space-y-6">
          <section className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-sm font-semibold">{t('integrations.snippets.externalTitle')}</h2>
                <p className="text-xs text-[var(--text-secondary)]">{t('integrations.snippets.externalDesc')}</p>
              </div>
              <div className="flex items-center gap-1">
                {(['curl', 'csharp', 'js'] as const).map((lang) => (
                  <Button
                    key={lang}
                    size="sm"
                    variant={snippetLang === lang ? 'default' : 'outline'}
                    onClick={() => setSnippetLang(lang)}
                  >
                    {lang === 'curl' ? 'cURL' : lang === 'csharp' ? 'C#' : 'JS'}
                  </Button>
                ))}
                <Button variant="ghost" size="sm" onClick={() => void copyText(snippets[snippetLang])}>
                  <Copy className="h-3.5 w-3.5" />
                </Button>
              </div>
            </div>
            <pre className="overflow-x-auto rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-4 font-mono text-xs leading-relaxed">
              {snippets[snippetLang]}
            </pre>
          </section>

          <section className="space-y-3 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-5">
            <div className="flex items-center justify-between">
              <div>
                <h2 className="text-sm font-semibold">{t('integrations.snippets.embedTitle')}</h2>
                <p className="text-xs text-[var(--text-secondary)]">{t('integrations.snippets.embedDesc')}</p>
              </div>
              <Button variant="ghost" size="sm" onClick={() => void copyText(embedScript)}>
                <Copy className="h-3.5 w-3.5" />
                <span>{t('common.copy')}</span>
              </Button>
            </div>
            <pre className="overflow-x-auto rounded-md border border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-3 font-mono text-xs">
              {embedScript}
            </pre>
          </section>
        </TabsContent>
      </Tabs>

      {/* Create API Key Dialog */}
      <Dialog open={createKeyOpen} onOpenChange={setCreateKeyOpen}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('integrations.apiKeys.create')}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="ak-name">{t('integrations.apiKeys.name')}</Label>
              <Input
                id="ak-name"
                value={keyName}
                onChange={(e) => setKeyName(e.target.value)}
                placeholder={t('integrations.apiKeys.namePlaceholder')}
              />
            </div>

            <div className="space-y-2">
              <Label>{t('integrations.apiKeys.scopes')}</Label>
              <div className="flex flex-wrap gap-2">
                {API_SCOPES.map((sc) => (
                  <Button
                    key={sc}
                    type="button"
                    size="sm"
                    variant={selectedScopes.includes(sc) ? 'default' : 'outline'}
                    onClick={() => toggleSelection(selectedScopes, sc, setSelectedScopes)}
                    className="font-mono text-xs"
                  >
                    {sc}
                  </Button>
                ))}
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="ak-exp">{t('integrations.apiKeys.expiresAt')}</Label>
              <Input id="ak-exp" type="date" value={keyExpires} onChange={(e) => setKeyExpires(e.target.value)} />
            </div>

            <div className="flex justify-end gap-2">
              <Button variant="outline" onClick={() => setCreateKeyOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button
                disabled={!keyName.trim() || createKeyMutation.isPending}
                onClick={() => createKeyMutation.mutate()}
              >
                {createKeyMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('integrations.apiKeys.create')}</span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* One-time API Key Reveal Dialog */}
      <Dialog open={Boolean(revealedKey)} onOpenChange={(o) => !o && setRevealedKey(null)}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t('integrations.apiKeys.createdTitle')}</DialogTitle>
            <DialogDescription>{t('integrations.apiKeys.createdWarning')}</DialogDescription>
          </DialogHeader>
          <div className="flex items-center gap-2 rounded-md border border-amber-200 bg-amber-50/70 p-3 font-mono text-xs text-amber-950 dark:border-amber-900/60 dark:bg-amber-950/40 dark:text-amber-200">
            <span className="flex-1 break-all">{revealedKey}</span>
            <Button variant="outline" size="sm" onClick={() => revealedKey && void copyText(revealedKey)}>
              <Copy className="h-3.5 w-3.5" />
            </Button>
          </div>
        </DialogContent>
      </Dialog>

      {/* Create Webhook Dialog */}
      <Dialog open={createHookOpen} onOpenChange={setCreateHookOpen}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t('integrations.webhooks.create')}</DialogTitle>
            <DialogDescription>{t('integrations.webhooks.urlHint')}</DialogDescription>
          </DialogHeader>
          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="wh-url">{t('integrations.webhooks.url')}</Label>
              <Input
                id="wh-url"
                type="url"
                value={hookUrl}
                onChange={(e) => setHookUrl(e.target.value)}
                placeholder={`https://api.yourdomain.com/webhooks/${brandConfig.brandName.toLowerCase()}`}
              />
            </div>

            <div className="space-y-2">
              <Label>{t('integrations.webhooks.events')}</Label>
              <div className="flex flex-wrap gap-1.5">
                {WEBHOOK_EVENTS.map((ev) => (
                  <Button
                    key={ev}
                    type="button"
                    size="sm"
                    variant={selectedEvents.includes(ev) ? 'default' : 'outline'}
                    onClick={() => toggleSelection(selectedEvents, ev, setSelectedEvents)}
                    className="font-mono text-xs"
                  >
                    {ev}
                  </Button>
                ))}
              </div>
            </div>

            <div className="flex items-center justify-between">
              <Label htmlFor="wh-active">{t('integrations.webhooks.isActive')}</Label>
              <Switch id="wh-active" checked={hookActive} onCheckedChange={setHookActive} />
            </div>

            <div className="flex justify-end gap-2">
              <Button variant="outline" onClick={() => setCreateHookOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button
                disabled={!hookUrl.trim() || createHookMutation.isPending}
                onClick={() => createHookMutation.mutate()}
              >
                {createHookMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('integrations.webhooks.create')}</span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* One-time Webhook Secret Reveal Dialog */}
      <Dialog open={Boolean(revealedSecret)} onOpenChange={(o) => !o && setRevealedSecret(null)}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t('integrations.webhooks.secretTitle')}</DialogTitle>
            <DialogDescription>{t('integrations.webhooks.secretWarning')}</DialogDescription>
          </DialogHeader>
          <div className="flex items-center gap-2 rounded-md border border-amber-200 bg-amber-50/70 p-3 font-mono text-xs text-amber-950 dark:border-amber-900/60 dark:bg-amber-950/40 dark:text-amber-200">
            <AlertTriangle className="h-4 w-4 shrink-0" />
            <span className="flex-1 break-all">{revealedSecret}</span>
            <Button variant="outline" size="sm" onClick={() => revealedSecret && void copyText(revealedSecret)}>
              <Copy className="h-3.5 w-3.5" />
            </Button>
          </div>
        </DialogContent>
      </Dialog>

      {/* Webhook Deliveries Dialog */}
      <Dialog open={Boolean(deliveriesWebhookId)} onOpenChange={(o) => !o && setDeliveriesWebhookId(null)}>
        <DialogContent className="max-h-[85vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t('integrations.webhooks.deliveriesTitle')}</DialogTitle>
          </DialogHeader>

          {deliveriesLoading && <Skeleton className="h-32 w-full" />}

          {deliveries && deliveries.length === 0 && (
            <p className="py-8 text-center text-sm text-[var(--text-muted)]">
              {t('integrations.webhooks.deliveriesEmpty')}
            </p>
          )}

          {deliveries && deliveries.length > 0 && (
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)]">
              {deliveries.map((d) => (
                <div key={d.id} className="space-y-1 p-3 text-xs">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div className="flex items-center gap-2">
                      <span className="font-mono font-medium">{d.eventType}</span>
                      <Badge variant={deliveryBadge(d.status)}>
                        {t(`integrations.webhooks.statuses.${d.status}`)}
                      </Badge>
                      {d.responseStatusCode && (
                        <span className="font-mono text-[var(--text-muted)]">HTTP {d.responseStatusCode}</span>
                      )}
                    </div>
                    <span className="text-[var(--text-muted)] tabular-nums">
                      {t('integrations.webhooks.attempt', { count: d.attemptCount })} ·{' '}
                      {formatDateTime(d.attemptedAtUtc ?? d.createdAtUtc, locale)}
                    </span>
                  </div>
                  {d.lastError && <p className="font-mono text-[11px] text-rose-600 dark:text-rose-400">{d.lastError}</p>}
                </div>
              ))}
            </div>
          )}
        </DialogContent>
      </Dialog>
    </div>
  )
}
