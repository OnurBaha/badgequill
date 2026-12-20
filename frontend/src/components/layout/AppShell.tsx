import { useState, type ReactNode } from 'react'
import { Link, NavLink, Navigate, Outlet, useNavigate } from 'react-router-dom'
import {
  ChevronLeft,
  ChevronRight,
  Code2,
  FileBadge2,
  LayoutDashboard,
  LayoutTemplate,
  LogOut,
  Menu,
  Settings,
  ShieldAlert,
  ShieldCheck,
  X,
} from 'lucide-react'
import { toast } from 'sonner'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'
import { BrandMark } from '@/components/common/BrandMark'
import { ThemeLangControls } from '@/components/common/ThemeLangControls'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import type { TrustTier, UserRole } from '@/types/api'

interface NavItem {
  to: string
  labelKey: string
  icon: ReactNode
  roles: UserRole[]
}

const NAV_ITEMS: NavItem[] = [
  {
    to: '/dashboard',
    labelKey: 'common.dashboard',
    icon: <LayoutDashboard className="h-4 w-4" />,
    roles: ['PlatformAdmin', 'OrgAdmin', 'Approver', 'Issuer'],
  },
  {
    to: '/documents',
    labelKey: 'common.documents',
    icon: <FileBadge2 className="h-4 w-4" />,
    roles: ['OrgAdmin', 'Approver', 'Issuer'],
  },
  {
    to: '/templates',
    labelKey: 'common.templates',
    icon: <LayoutTemplate className="h-4 w-4" />,
    roles: ['OrgAdmin', 'Approver', 'Issuer'],
  },
  {
    to: '/trust',
    labelKey: 'common.trustCenter',
    icon: <ShieldCheck className="h-4 w-4" />,
    roles: ['OrgAdmin'],
  },
  {
    to: '/integrations',
    labelKey: 'common.integrations',
    icon: <Code2 className="h-4 w-4" />,
    roles: ['OrgAdmin'],
  },
  {
    to: '/settings',
    labelKey: 'common.settings',
    icon: <Settings className="h-4 w-4" />,
    roles: ['OrgAdmin'],
  },
  {
    to: '/admin/kyb',
    labelKey: 'common.adminKyb',
    icon: <ShieldAlert className="h-4 w-4" />,
    roles: ['PlatformAdmin'],
  },
]

function trustBadgeVariant(tier: TrustTier): 'blue' | 'emerald' | 'amber' {
  if (tier === 'OfficiallyVerified') return 'blue'
  if (tier === 'DomainVerified') return 'emerald'
  return 'amber'
}

export function AppShell() {
  const { user, isLoading, isAuthenticated, logout } = useAuth()
  const { t } = useI18n()
  const navigate = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [mobileOpen, setMobileOpen] = useState(false)

  if (isLoading) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-[var(--bg-canvas)] p-6">
        <div className="w-full max-w-sm space-y-3">
          <Skeleton className="h-8 w-40" />
          <Skeleton className="h-24 w-full" />
        </div>
      </div>
    )
  }

  if (!isAuthenticated || !user) {
    return <Navigate to="/login" replace />
  }

  const visibleNav = NAV_ITEMS.filter((item) => item.roles.includes(user.role))

  const handleLogout = async () => {
    await logout()
    toast.success(t('auth.logoutSuccess'))
    navigate('/login', { replace: true })
  }

  const renderSidebarLinks = (isCompact: boolean, onSelect?: () => void) => (
    <nav className="flex-1 space-y-1 px-2.5 py-3" aria-label={t('nav.navigation')}>
      {visibleNav.map((item) => (
        <NavLink
          key={item.to}
          to={item.to}
          onClick={onSelect}
          title={isCompact ? t(item.labelKey) : undefined}
          className={({ isActive }) =>
            cn(
              'flex items-center gap-2.5 rounded-md px-2.5 py-2 text-sm font-medium transition-colors',
              isActive
                ? 'bg-[var(--bg-muted)] text-[var(--text-primary)]'
                : 'text-[var(--text-secondary)] hover:bg-[var(--bg-subtle)] hover:text-[var(--text-primary)]',
              isCompact && 'justify-center px-0',
            )
          }
        >
          {item.icon}
          {!isCompact && <span className="truncate">{t(item.labelKey)}</span>}
        </NavLink>
      ))}
    </nav>
  )

  return (
    <div className="flex min-h-screen bg-[var(--bg-canvas)] text-[var(--text-primary)]">
      {/* Desktop Sidebar */}
      <aside
        className={cn(
          'hidden md:flex flex-col border-r border-[var(--border-hairline)] bg-[var(--bg-surface)] transition-[width] duration-150',
          collapsed ? 'w-16' : 'w-60',
        )}
      >
        <div className="flex h-14 items-center justify-between border-b border-[var(--border-hairline)] px-3.5">
          <Link to="/dashboard" className="overflow-hidden">
            <BrandMark compact={collapsed} />
          </Link>
          <Button
            type="button"
            variant="ghost"
            size="icon"
            onClick={() => setCollapsed((c) => !c)}
            aria-label={collapsed ? t('nav.expandSidebar') : t('nav.collapseSidebar')}
            className="h-7 w-7 shrink-0"
          >
            {collapsed ? <ChevronRight className="h-4 w-4" /> : <ChevronLeft className="h-4 w-4" />}
          </Button>
        </div>

        {renderSidebarLinks(collapsed)}

        <div className="border-t border-[var(--border-hairline)] p-3">
          {!collapsed && (
            <div className="mb-2.5 px-1">
              <p className="truncate text-xs font-medium text-[var(--text-primary)]">{user.fullName}</p>
              <p className="truncate text-[11px] text-[var(--text-muted)]">{t(`roles.${user.role}`)}</p>
            </div>
          )}
          <Button
            type="button"
            variant="ghost"
            size={collapsed ? 'icon' : 'sm'}
            onClick={handleLogout}
            className={cn('w-full justify-start text-[var(--text-secondary)]', collapsed && 'justify-center')}
            title={collapsed ? t('common.signOut') : undefined}
          >
            <LogOut className="h-4 w-4" />
            {!collapsed && <span>{t('common.signOut')}</span>}
          </Button>
        </div>
      </aside>

      {/* Mobile Drawer */}
      {mobileOpen && (
        <div className="fixed inset-0 z-50 flex md:hidden">
          <div className="fixed inset-0 bg-slate-950/50" onClick={() => setMobileOpen(false)} />
          <div className="relative z-10 flex w-64 flex-col border-r border-[var(--border-hairline)] bg-[var(--bg-surface)]">
            <div className="flex h-14 items-center justify-between border-b border-[var(--border-hairline)] px-4">
              <BrandMark />
              <Button variant="ghost" size="icon" onClick={() => setMobileOpen(false)} className="h-8 w-8">
                <X className="h-4 w-4" />
              </Button>
            </div>
            {renderSidebarLinks(false, () => setMobileOpen(false))}
            <div className="border-t border-[var(--border-hairline)] p-3">
              <Button variant="ghost" size="sm" onClick={handleLogout} className="w-full justify-start">
                <LogOut className="h-4 w-4" />
                <span>{t('common.signOut')}</span>
              </Button>
            </div>
          </div>
        </div>
      )}

      {/* Main Content Area */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-14 items-center justify-between border-b border-[var(--border-hairline)] bg-[var(--bg-canvas)]/90 px-4 backdrop-blur-md sm:px-6">
          <div className="flex min-w-0 items-center gap-3">
            <Button
              type="button"
              variant="ghost"
              size="icon"
              onClick={() => setMobileOpen(true)}
              className="h-8 w-8 md:hidden"
              aria-label="Menu"
            >
              <Menu className="h-4 w-4" />
            </Button>

            {user.organization ? (
              <div className="flex min-w-0 items-center gap-2.5">
                <span className="truncate text-sm font-medium text-[var(--text-primary)]">
                  {user.organization.name}
                </span>
                <Badge variant={trustBadgeVariant(user.organization.trustTier)} className="hidden sm:inline-flex">
                  {t(`verify.trustTier.${user.organization.trustTier}`)}
                </Badge>
              </div>
            ) : (
              <Badge variant="blue">{t('roles.PlatformAdmin')}</Badge>
            )}
          </div>

          <div className="flex items-center gap-2">
            <Button asChild variant="outline" size="sm" className="hidden sm:inline-flex">
              <Link to="/">{t('nav.publicVerify')}</Link>
            </Button>
            <ThemeLangControls />
          </div>
        </header>

        <main className="flex-1 p-4 sm:p-6 lg:p-8">
          <div className="mx-auto max-w-6xl">
            <Outlet />
          </div>
        </main>
      </div>
    </div>
  )
}
