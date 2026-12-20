import { useMemo } from 'react'
import { Link, Navigate, useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Check, Loader2 } from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useAuth } from '@/auth/AuthContext'
import { useI18n } from '@/i18n/I18nContext'
import { ApiError } from '@/lib/api'
import { BrandMark } from '@/components/common/BrandMark'
import { ThemeLangControls } from '@/components/common/ThemeLangControls'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

const DEV_ACCOUNTS = [
  { label: 'OrgAdmin', email: 'orgadmin@kalibreakademi.com', password: 'Demo123!Dev' },
  { label: 'Approver', email: 'approver@kalibreakademi.com', password: 'Demo123!Dev' },
  { label: 'Issuer', email: 'issuer@kalibreakademi.com', password: 'Demo123!Dev' },
  { label: 'SuperAdmin', email: 'admin@kalibreworks.com', password: 'Admin123!Dev' },
] as const

export function LoginPage() {
  const { isAuthenticated, login } = useAuth()
  const { t } = useI18n()
  const navigate = useNavigate()

  const schema = useMemo(
    () =>
      z.object({
        email: z.string().trim().email(t('auth.validation.emailRequired')),
        password: z.string().min(1, t('auth.validation.passwordRequired')),
      }),
    [t],
  )

  type FormValues = z.infer<typeof schema>

  const {
    register,
    handleSubmit,
    setValue,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: { email: '', password: '' },
  })

  if (isAuthenticated) {
    return <Navigate to="/dashboard" replace />
  }

  const onSubmit = async (values: FormValues) => {
    try {
      await login(values)
      toast.success(t('auth.loginSuccess'))
      navigate('/dashboard', { replace: true })
    } catch (error) {
      const msg = error instanceof ApiError ? error.message : t('verify.errorFetch')
      toast.error(msg)
    }
  }

  return (
    <div className="grid min-h-screen bg-[var(--bg-canvas)] lg:grid-cols-2">
      {/* Left institutional statement */}
      <div className="hidden flex-col justify-between border-r border-[var(--border-hairline)] bg-[var(--bg-subtle)] p-10 lg:flex">
        <Link to="/">
          <BrandMark />
        </Link>

        <div className="max-w-md space-y-6">
          <h1 className="text-2xl font-semibold tracking-tight text-[var(--text-primary)]">
            {t('auth.asideHeadline')}
          </h1>
          <ul className="space-y-3 text-sm text-[var(--text-secondary)]">
            {[t('auth.asideBullet1'), t('auth.asideBullet2'), t('auth.asideBullet3')].map((item) => (
              <li key={item} className="flex items-start gap-2.5">
                <Check className="mt-0.5 h-4 w-4 shrink-0 text-emerald-600 dark:text-emerald-400" />
                <span>{item}</span>
              </li>
            ))}
          </ul>
        </div>

        <p className="text-xs text-[var(--text-muted)]">© 2026 {brandConfig.studioName}</p>
      </div>

      {/* Right form column */}
      <div className="flex flex-col p-6 sm:p-10">
        <div className="flex items-center justify-between">
          <Link to="/" className="lg:hidden">
            <BrandMark />
          </Link>
          <div className="ml-auto">
            <ThemeLangControls />
          </div>
        </div>

        <div className="mx-auto my-auto w-full max-w-sm py-10">
          <div className="mb-7 space-y-1.5">
            <h2 className="text-xl font-semibold tracking-tight text-[var(--text-primary)]">
              {t('auth.loginTitle')}
            </h2>
            <p className="text-sm text-[var(--text-secondary)]">{t('auth.loginSubtitle')}</p>
          </div>

          <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
            <div className="space-y-1.5">
              <Label htmlFor="login-email">{t('auth.email')}</Label>
              <Input
                id="login-email"
                type="email"
                autoComplete="email"
                placeholder="name@company.com"
                {...register('email')}
              />
              {errors.email && <p className="text-xs text-rose-600 dark:text-rose-400">{errors.email.message}</p>}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="login-password">{t('auth.password')}</Label>
              <Input
                id="login-password"
                type="password"
                autoComplete="current-password"
                {...register('password')}
              />
              {errors.password && (
                <p className="text-xs text-rose-600 dark:text-rose-400">{errors.password.message}</p>
              )}
            </div>

            <Button type="submit" className="w-full" disabled={isSubmitting}>
              {isSubmitting && <Loader2 className="h-4 w-4 animate-spin" />}
              <span>{t('auth.submitLogin')}</span>
            </Button>
          </form>

          {import.meta.env.DEV && (
            <div className="mt-6 border-t border-[var(--border-hairline)] pt-5">
              <p className="mb-2.5 text-[11px] font-medium uppercase tracking-wider text-[var(--text-muted)]">
                {t('auth.devQuickFill')}
              </p>
              <div className="grid grid-cols-2 gap-1.5">
                {DEV_ACCOUNTS.map((acc) => (
                  <Button
                    key={acc.label}
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => {
                      setValue('email', acc.email, { shouldValidate: true })
                      setValue('password', acc.password, { shouldValidate: true })
                    }}
                    className="justify-start font-mono text-[11px]"
                  >
                    {acc.label}
                  </Button>
                ))}
              </div>
            </div>
          )}

          <p className="mt-6 text-center text-sm text-[var(--text-secondary)]">
            {t('auth.noAccount')}{' '}
            <Link to="/register" className="font-medium text-[var(--text-primary)] underline underline-offset-4">
              {t('common.signUp')}
            </Link>
          </p>
        </div>
      </div>
    </div>
  )
}
