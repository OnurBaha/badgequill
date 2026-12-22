import { Link } from 'react-router-dom'
import { ArrowRight } from 'lucide-react'
import { BrandMark } from '@/components/common/BrandMark'
import { ThemeLangControls } from '@/components/common/ThemeLangControls'
import { Button } from '@/components/ui/button'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'

export function PublicHeader() {
  const { isAuthenticated } = useAuth()
  const { t } = useI18n()

  return (
    <header className="sticky top-0 z-30 border-b border-[var(--border-hairline)] bg-[var(--bg-canvas)]/90 backdrop-blur-md">
      <div className="mx-auto flex h-14 max-w-6xl items-center justify-between px-4 sm:px-6">
        <div className="flex items-center gap-4">
          <Link to="/" className="focus:outline-none">
            <BrandMark />
          </Link>
          <nav className="hidden items-center gap-1 md:flex">
            <Button asChild variant="ghost" size="sm">
              <Link to="/wallet">{t('wallet.navLabel')}</Link>
            </Button>
            <Button asChild variant="ghost" size="sm">
              <Link to="/bulk-verify">{t('bulkVerify.navLabel')}</Link>
            </Button>
          </nav>
        </div>

        <div className="flex items-center gap-2 sm:gap-3">
          <ThemeLangControls />
          <div className="h-4 w-px bg-[var(--border-hairline)]" />
          {isAuthenticated ? (
            <Button asChild size="sm">
              <Link to="/dashboard">
                {t('nav.openDashboard')}
                <ArrowRight className="h-3.5 w-3.5" />
              </Link>
            </Button>
          ) : (
            <>
              <Button asChild variant="ghost" size="sm">
                <Link to="/login">{t('common.signIn')}</Link>
              </Button>
              <Button asChild size="sm" className="hidden sm:inline-flex">
                <Link to="/register">{t('common.signUp')}</Link>
              </Button>
            </>
          )}
        </div>
      </div>
    </header>
  )
}
