import { useEffect, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  AlertTriangle,
  Building2,
  Loader2,
  PenTool,
  Plus,
  Save,
  Trash2,
  Upload,
  Users,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError, apiRequest } from '@/lib/api'
import { formatDateTime, parseJsonSafe } from '@/lib/utils'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Select } from '@/components/ui/select'
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import type { OrganizationProfileDto, SignerDto, TeamMemberDto, UserRole } from '@/types/api'

const ORG_ROLES: UserRole[] = ['OrgAdmin', 'Approver', 'Issuer']

export function SettingsPage() {
  const { user, refreshUser } = useAuth()
  const { t, locale } = useI18n()
  const queryClient = useQueryClient()

  // Profile form state
  const [orgName, setOrgName] = useState('')
  const [legalEntityName, setLegalEntityName] = useState('')
  const [websiteDomain, setWebsiteDomain] = useState('')
  const [primaryColor, setPrimaryColor] = useState('#0F172A')
  const [requireApproval, setRequireApproval] = useState(false)
  const [enableDirectory, setEnableDirectory] = useState(false)
  const [reminderDaysInput, setReminderDaysInput] = useState('30, 7, 1')
  const logoInputRef = useRef<HTMLInputElement | null>(null)

  // Signer modal state
  const [signerOpen, setSignerOpen] = useState(false)
  const [signerName, setSignerName] = useState('')
  const [signerTitle, setSignerTitle] = useState('')
  const [signerDefault, setSignerDefault] = useState(false)

  // Team modal state
  const [teamOpen, setTeamOpen] = useState(false)
  const [memberName, setMemberName] = useState('')
  const [memberEmail, setMemberEmail] = useState('')
  const [memberPassword, setMemberPassword] = useState('')
  const [memberRole, setMemberRole] = useState<UserRole>('Issuer')

  const { data: profile, isLoading: profileLoading, isError, refetch } = useQuery({
    queryKey: ['organization', 'profile'],
    queryFn: () => apiRequest<OrganizationProfileDto>('/api/organization'),
  })

  const { data: signers, isLoading: signersLoading } = useQuery({
    queryKey: ['organization', 'signers'],
    queryFn: () => apiRequest<SignerDto[]>('/api/organization/signers'),
  })

  const { data: team, isLoading: teamLoading } = useQuery({
    queryKey: ['organization', 'team'],
    queryFn: () => apiRequest<TeamMemberDto[]>('/api/organization/team'),
  })

  useEffect(() => {
    if (!profile) return
    setOrgName(profile.name)
    setLegalEntityName(profile.legalEntityName ?? '')
    setWebsiteDomain(profile.websiteDomain ?? '')
    setPrimaryColor(profile.primaryColor || '#0F172A')
    setRequireApproval(profile.requireApprovalWorkflow)
    setEnableDirectory(profile.enablePublicDirectory)
    const days = parseJsonSafe<number[]>(profile.renewalReminderDaysJson, [30, 7, 1])
    setReminderDaysInput(days.join(', '))
  }, [profile])

  const saveProfileMutation = useMutation({
    mutationFn: () => {
      const parsedDays = reminderDaysInput
        .split(',')
        .map((s) => Number(s.trim()))
        .filter((n) => Number.isInteger(n) && n > 0 && n <= 365)

      return apiRequest<OrganizationProfileDto>('/api/organization/profile', {
        method: 'PUT',
        body: {
          name: orgName.trim(),
          legalEntityName: legalEntityName.trim() || null,
          websiteDomain: websiteDomain.trim() || null,
          primaryColor,
          requireApprovalWorkflow: requireApproval,
          enablePublicDirectory: enableDirectory,
          renewalReminderDays: parsedDays.length > 0 ? parsedDays : [30, 7, 1],
        },
      })
    },
    onSuccess: () => {
      toast.success(t('settings.profile.saved'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
      void refreshUser()
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const uploadLogoMutation = useMutation({
    mutationFn: (file: File) => {
      const formData = new FormData()
      formData.append('file', file)
      return apiRequest<{ logoPath: string }>('/api/organization/logo', {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: () => {
      toast.success(t('settings.profile.logoUploaded'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'profile'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const createSignerMutation = useMutation({
    mutationFn: () =>
      apiRequest<SignerDto>('/api/organization/signers', {
        method: 'POST',
        body: { fullName: signerName.trim(), title: signerTitle.trim(), isDefault: signerDefault },
      }),
    onSuccess: () => {
      toast.success(t('settings.signers.created'))
      setSignerOpen(false)
      setSignerName('')
      setSignerTitle('')
      setSignerDefault(false)
      void queryClient.invalidateQueries({ queryKey: ['organization', 'signers'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const toggleDefaultSignerMutation = useMutation({
    mutationFn: (signer: SignerDto) =>
      apiRequest<SignerDto>(`/api/organization/signers/${signer.id}`, {
        method: 'PUT',
        body: { fullName: signer.fullName, title: signer.title, isDefault: !signer.isDefault },
      }),
    onSuccess: () => {
      toast.success(t('settings.signers.updated'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'signers'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const uploadSignatureMutation = useMutation({
    mutationFn: ({ id, file }: { id: string; file: File }) => {
      const formData = new FormData()
      formData.append('file', file)
      return apiRequest<SignerDto>(`/api/organization/signers/${id}/signature`, {
        method: 'POST',
        body: formData,
      })
    },
    onSuccess: () => {
      toast.success(t('settings.signers.signatureUploaded'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'signers'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const deleteSignerMutation = useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/api/organization/signers/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      toast.success(t('settings.signers.deleted'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'signers'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const createMemberMutation = useMutation({
    mutationFn: () =>
      apiRequest<TeamMemberDto>('/api/organization/team', {
        method: 'POST',
        body: {
          fullName: memberName.trim(),
          email: memberEmail.trim(),
          temporaryPassword: memberPassword,
          role: memberRole,
        },
      }),
    onSuccess: () => {
      toast.success(t('settings.team.created'))
      setTeamOpen(false)
      setMemberName('')
      setMemberEmail('')
      setMemberPassword('')
      setMemberRole('Issuer')
      void queryClient.invalidateQueries({ queryKey: ['organization', 'team'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const updateMemberMutation = useMutation({
    mutationFn: ({ userId, role, isActive }: { userId: string; role: UserRole; isActive: boolean }) =>
      apiRequest<TeamMemberDto>(`/api/organization/team/${userId}`, {
        method: 'PUT',
        body: { role, isActive },
      }),
    onSuccess: () => {
      toast.success(t('settings.team.updated'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'team'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  const deleteMemberMutation = useMutation({
    mutationFn: (userId: string) => apiRequest<void>(`/api/organization/team/${userId}`, { method: 'DELETE' }),
    onSuccess: () => {
      toast.success(t('settings.team.deleted'))
      void queryClient.invalidateQueries({ queryKey: ['organization', 'team'] })
    },
    onError: (err) => toast.error(err instanceof ApiError ? err.message : t('verify.errorFetch')),
  })

  if (profileLoading) {
    return (
      <div className="space-y-4">
        <Skeleton className="h-10 w-64" />
        <Skeleton className="h-64 w-full" />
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

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">{t('settings.title')}</h1>
        <p className="mt-1 text-sm text-[var(--text-secondary)]">{t('settings.subtitle')}</p>
      </div>

      <Tabs defaultValue="profile">
        <TabsList>
          <TabsTrigger value="profile">
            <Building2 className="h-3.5 w-3.5" />
            <span>{t('settings.tabs.profile')}</span>
          </TabsTrigger>
          <TabsTrigger value="signers">
            <PenTool className="h-3.5 w-3.5" />
            <span>{t('settings.tabs.signers')}</span>
          </TabsTrigger>
          <TabsTrigger value="team">
            <Users className="h-3.5 w-3.5" />
            <span>{t('settings.tabs.team')}</span>
          </TabsTrigger>
        </TabsList>

        {/* Organization Profile */}
        <TabsContent value="profile">
          <form
            onSubmit={(e) => {
              e.preventDefault()
              saveProfileMutation.mutate()
            }}
            className="max-w-2xl space-y-5 rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)] p-6"
          >
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="set-name">{t('settings.profile.name')}</Label>
                <Input id="set-name" value={orgName} onChange={(e) => setOrgName(e.target.value)} required />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="set-legal">{t('settings.profile.legalEntityName')}</Label>
                <Input
                  id="set-legal"
                  value={legalEntityName}
                  onChange={(e) => setLegalEntityName(e.target.value)}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="set-domain">{t('settings.profile.websiteDomain')}</Label>
                <Input
                  id="set-domain"
                  value={websiteDomain}
                  onChange={(e) => setWebsiteDomain(e.target.value)}
                  placeholder="company.com"
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="set-color">{t('settings.profile.primaryColor')}</Label>
                <div className="flex gap-2">
                  <Input
                    id="set-color"
                    type="color"
                    value={primaryColor}
                    onChange={(e) => setPrimaryColor(e.target.value)}
                    className="w-12 cursor-pointer p-1"
                  />
                  <Input
                    value={primaryColor}
                    onChange={(e) => setPrimaryColor(e.target.value)}
                    className="font-mono"
                  />
                </div>
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="set-reminders">{t('settings.profile.reminderDays')}</Label>
              <Input
                id="set-reminders"
                value={reminderDaysInput}
                onChange={(e) => setReminderDaysInput(e.target.value)}
                className="font-mono"
              />
              <p className="text-xs text-[var(--text-muted)]">{t('settings.profile.reminderDaysHint')}</p>
            </div>

            <div className="space-y-4 border-y border-[var(--border-hairline)] py-4">
              <div className="flex items-start justify-between gap-4">
                <div>
                  <p className="text-sm font-medium">{t('settings.profile.requireApproval')}</p>
                  <p className="text-xs text-[var(--text-secondary)]">
                    {t('settings.profile.requireApprovalDesc')}
                  </p>
                </div>
                <Switch checked={requireApproval} onCheckedChange={setRequireApproval} />
              </div>

              <div className="flex items-start justify-between gap-4">
                <div>
                  <p className="text-sm font-medium">{t('settings.profile.enablePublicDirectory')}</p>
                  <p className="text-xs text-[var(--text-secondary)]">
                    {t('settings.profile.enablePublicDirectoryDesc')}
                  </p>
                </div>
                <Switch checked={enableDirectory} onCheckedChange={setEnableDirectory} />
              </div>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <input
                  ref={logoInputRef}
                  type="file"
                  accept="image/png,image/jpeg"
                  className="hidden"
                  onChange={(e) => {
                    const file = e.target.files?.[0]
                    if (file) uploadLogoMutation.mutate(file)
                    e.target.value = ''
                  }}
                />
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  disabled={uploadLogoMutation.isPending}
                  onClick={() => logoInputRef.current?.click()}
                >
                  {uploadLogoMutation.isPending ? (
                    <Loader2 className="h-3.5 w-3.5 animate-spin" />
                  ) : (
                    <Upload className="h-3.5 w-3.5" />
                  )}
                  <span>{t('settings.profile.uploadLogo')}</span>
                </Button>
              </div>

              <Button type="submit" disabled={saveProfileMutation.isPending || !orgName.trim()}>
                {saveProfileMutation.isPending ? (
                  <Loader2 className="h-4 w-4 animate-spin" />
                ) : (
                  <Save className="h-4 w-4" />
                )}
                <span>{t('settings.profile.save')}</span>
              </Button>
            </div>
          </form>
        </TabsContent>

        {/* Signers Tab */}
        <TabsContent value="signers" className="space-y-4">
          <div className="flex justify-end">
            <Button size="sm" onClick={() => setSignerOpen(true)}>
              <Plus className="h-4 w-4" />
              <span>{t('settings.signers.add')}</span>
            </Button>
          </div>

          {signersLoading && <Skeleton className="h-40 w-full" />}

          {signers && signers.length === 0 && (
            <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-12 text-center text-sm text-[var(--text-muted)]">
              {t('settings.signers.empty')}
            </div>
          )}

          {signers && signers.length > 0 && (
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
              {signers.map((signer) => (
                <div key={signer.id} className="flex flex-wrap items-center justify-between gap-4 p-4">
                  <div className="space-y-1">
                    <div className="flex items-center gap-2">
                      <span className="text-sm font-medium">{signer.fullName}</span>
                      {signer.isDefault && <Badge variant="blue">{t('settings.signers.defaultBadge')}</Badge>}
                    </div>
                    <p className="text-xs text-[var(--text-secondary)]">
                      {signer.title} ·{' '}
                      <span className="text-[var(--text-muted)]">
                        {signer.signatureImagePath
                          ? t('settings.signers.hasSignature')
                          : t('settings.signers.noSignature')}
                      </span>
                    </p>
                  </div>

                  <div className="flex flex-wrap items-center gap-2">
                    <label className="inline-flex cursor-pointer items-center gap-1.5 rounded-md border border-[var(--border-hairline)] px-2.5 py-1.5 text-xs font-medium hover:bg-[var(--bg-subtle)]">
                      <Upload className="h-3.5 w-3.5" />
                      <span>{t('settings.signers.uploadSignature')}</span>
                      <input
                        type="file"
                        accept="image/png,image/jpeg"
                        className="hidden"
                        onChange={(e) => {
                          const file = e.target.files?.[0]
                          if (file) uploadSignatureMutation.mutate({ id: signer.id, file })
                          e.target.value = ''
                        }}
                      />
                    </label>
                    <Switch
                      checked={signer.isDefault}
                      onCheckedChange={() => toggleDefaultSignerMutation.mutate(signer)}
                      ariaLabel={signer.fullName}
                    />
                    <Button
                      variant="ghost"
                      size="icon"
                      className="h-8 w-8 text-[var(--text-muted)] hover:text-rose-600"
                      onClick={() => deleteSignerMutation.mutate(signer.id)}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </TabsContent>

        {/* Team & Roles Tab */}
        <TabsContent value="team" className="space-y-4">
          <div className="flex justify-end">
            <Button size="sm" onClick={() => setTeamOpen(true)}>
              <Plus className="h-4 w-4" />
              <span>{t('settings.team.add')}</span>
            </Button>
          </div>

          {teamLoading && <Skeleton className="h-40 w-full" />}

          {team && team.length === 0 && (
            <div className="rounded-lg border border-dashed border-[var(--border-hairline)] py-12 text-center text-sm text-[var(--text-muted)]">
              {t('settings.team.empty')}
            </div>
          )}

          {team && team.length > 0 && (
            <div className="divide-y divide-[var(--border-hairline)] rounded-lg border border-[var(--border-hairline)] bg-[var(--bg-surface)]">
              {team.map((member) => {
                const isSelf = member.id === user?.id
                return (
                  <div key={member.id} className="flex flex-wrap items-center justify-between gap-4 p-4">
                    <div className="space-y-0.5">
                      <div className="flex items-center gap-2">
                        <span className="text-sm font-medium">{member.fullName}</span>
                        <Badge variant={member.isActive ? 'emerald' : 'rose'}>
                          {member.isActive ? t('settings.team.active') : t('settings.team.inactive')}
                        </Badge>
                      </div>
                      <p className="text-xs text-[var(--text-secondary)]">
                        {member.email}
                        {member.lastLoginAtUtc
                          ? ` · ${t('settings.team.lastLogin')}: ${formatDateTime(member.lastLoginAtUtc, locale)}`
                          : ''}
                      </p>
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                      <Select
                        value={member.role}
                        disabled={isSelf}
                        onChange={(e) =>
                          updateMemberMutation.mutate({
                            userId: member.id,
                            role: e.target.value as UserRole,
                            isActive: member.isActive,
                          })
                        }
                        className="h-8 w-40 text-xs"
                      >
                        {ORG_ROLES.map((r) => (
                          <option key={r} value={r}>
                            {t(`roles.${r}`)}
                          </option>
                        ))}
                      </Select>

                      <Switch
                        checked={member.isActive}
                        disabled={isSelf}
                        onCheckedChange={(checked) =>
                          updateMemberMutation.mutate({
                            userId: member.id,
                            role: member.role,
                            isActive: checked,
                          })
                        }
                        ariaLabel={member.fullName}
                      />

                      {!isSelf && (
                        <Button
                          variant="ghost"
                          size="icon"
                          className="h-8 w-8 text-[var(--text-muted)] hover:text-rose-600"
                          onClick={() => deleteMemberMutation.mutate(member.id)}
                        >
                          <Trash2 className="h-4 w-4" />
                        </Button>
                      )}
                    </div>
                  </div>
                )
              })}
            </div>
          )}
        </TabsContent>
      </Tabs>

      {/* Add Signer Dialog */}
      <Dialog open={signerOpen} onOpenChange={setSignerOpen}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('settings.signers.add')}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="sg-name">{t('settings.signers.fullName')}</Label>
              <Input id="sg-name" value={signerName} onChange={(e) => setSignerName(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="sg-title">{t('settings.signers.title')}</Label>
              <Input id="sg-title" value={signerTitle} onChange={(e) => setSignerTitle(e.target.value)} />
            </div>
            <div className="flex items-center justify-between">
              <Label htmlFor="sg-default">{t('settings.signers.isDefault')}</Label>
              <Switch id="sg-default" checked={signerDefault} onCheckedChange={setSignerDefault} />
            </div>
            <div className="flex justify-end gap-2">
              <Button variant="outline" onClick={() => setSignerOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button
                disabled={!signerName.trim() || !signerTitle.trim() || createSignerMutation.isPending}
                onClick={() => createSignerMutation.mutate()}
              >
                {createSignerMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('settings.signers.add')}</span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>

      {/* Add Team Member Dialog */}
      <Dialog open={teamOpen} onOpenChange={setTeamOpen}>
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('settings.team.add')}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="tm-name">{t('settings.team.fullName')}</Label>
              <Input id="tm-name" value={memberName} onChange={(e) => setMemberName(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="tm-email">{t('settings.team.email')}</Label>
              <Input id="tm-email" type="email" value={memberEmail} onChange={(e) => setMemberEmail(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="tm-pass">{t('settings.team.tempPassword')}</Label>
              <Input
                id="tm-pass"
                type="password"
                value={memberPassword}
                onChange={(e) => setMemberPassword(e.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="tm-role">{t('settings.team.role')}</Label>
              <Select
                id="tm-role"
                value={memberRole}
                onChange={(e) => setMemberRole(e.target.value as UserRole)}
              >
                {ORG_ROLES.map((r) => (
                  <option key={r} value={r}>
                    {t(`roles.${r}`)}
                  </option>
                ))}
              </Select>
            </div>
            <div className="flex justify-end gap-2">
              <Button variant="outline" onClick={() => setTeamOpen(false)}>
                {t('common.cancel')}
              </Button>
              <Button
                disabled={
                  !memberName.trim() ||
                  !memberEmail.trim() ||
                  memberPassword.length < 10 ||
                  createMemberMutation.isPending
                }
                onClick={() => createMemberMutation.mutate()}
              >
                {createMemberMutation.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>{t('settings.team.add')}</span>
              </Button>
            </div>
          </div>
        </DialogContent>
      </Dialog>
    </div>
  )
}
