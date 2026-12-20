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

const PASSWORD_REGEX = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z0-9]).{10,128}$/
const SLUG_REGEX = /^[a-z0-9]+(?:-[a-z0-9]+)*$/

export function RegisterPage() {
  const { isAuthenticated, register: registerOrg } = useAuth()
  const { t } = useI18n()
  const navigate = useNavigate()

  const schema = useMemo(
    () =>
      z.object({
        organizationName: z.string().trim().min(2, t('auth.validation.nameMin')).max(200),
        organizationSlug: z
          .string()
          .trim()
          .refine((val) => val === '' || SLUG_REGEX.test(val), t('auth.validation.slugFormat')),
        websiteDomain: z.string().trim().max(255),
        fullName: z.string().trim().min(2, t('auth.validation.nameMin')).max(200),
        email: z.string().trim().email(t('auth.validation.emailRequired')),
        password: z.string().regex(PASSWORD_REGEX, t('auth.validation.passwordStrong')),
      }),
    [t],
  )

  type FormValues = z.infer<typeof schema>

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      organizationName: '',
      organizationSlug: '',
      websiteDomain: '',
      fullName: '',
      email: '',
      password: '',
    },
  })

  if (isAuthenticated) {
    return <Navigate to="/dashboard" replace />
  }

  const onSubmit = async (values: FormValues) => {
    try {
      await registerOrg({
        organizationName: values.organizationName,
        organizationSlug: values.organizationSlug || undefined,
        websiteDomain: values.websiteDomain || undefined,
        fullName: values.fullName,
        email: values.email,
        password: values.password,
      })
      toast.success(t('auth.registerSuccess'))
      navigate('/dashboard', { replace: true })
    } catch (error) {
      const msg = error instanceof ApiError ? error.message : t('verify.errorFetch')
      toast.error(msg)
    }
  }

  return (
    <div className="grid min-h-screen bg-[var(--bg-canvas)] lg:grid-cols-2">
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

      <div className="flex flex-col p-6 sm:p-10">
        <div className="flex items-center justify-between">
          <Link to="/" className="lg:hidden">
            <BrandMark />
          </Link>
          <div className="ml-auto">
            <ThemeLangControls />
          </div>
        </div>

        <div className="mx-auto my-auto w-full max-w-md py-8">
          <div className="mb-6 space-y-1.5">
            <h2 className="text-xl font-semibold tracking-tight text-[var(--text-primary)]">
              {t('auth.registerTitle')}
            </h2>
            <p className="text-sm text-[var(--text-secondary)]">{t('auth.registerSubtitle')}</p>
          </div>

          <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
            <div className="space-y-1.5">
              <Label htmlFor="reg-org-name">{t('auth.organizationName')}</Label>
              <Input id="reg-org-name" placeholder="Kalibre Akademi" {...register('organizationName')} />
              {errors.organizationName && (
                <p className="text-xs text-rose-600 dark:text-rose-400">{errors.organizationName.message}</p>
              )}
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="reg-slug">{t('auth.organizationSlug')}</Label>
                <Input id="reg-slug" placeholder="kalibre-akademi" {...register('organizationSlug')} />
                {errors.organizationSlug && (
                  <p className="text-xs text-rose-600 dark:text-rose-400">{errors.organizationSlug.message}</p>
                )}
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="reg-domain">{t('auth.websiteDomain')}</Label>
                <Input id="reg-domain" placeholder="kalibreakademi.com" {...register('websiteDomain')} />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="reg-fullname">{t('auth.fullName')}</Label>
              <Input id="reg-fullname" placeholder="Selin Kaya" {...register('fullName')} />
              {errors.fullName && (
                <p className="text-xs text-rose-600 dark:text-rose-400">{errors.fullName.message}</p>
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="reg-email">{t('auth.email')}</Label>
              <Input id="reg-email" type="email" autoComplete="email" placeholder="selin@kalibreakademi.com" {...register('email')} />
              {errors.email && <p className="text-xs text-rose-600 dark:text-rose-400">{errors.email.message}</p>}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="reg-password">{t('auth.password')}</Label>
              <Input id="reg-password" type="password" autoComplete="new-password" {...register('password')} />
              {errors.password && (
                <p className="text-xs text-rose-600 dark:text-rose-400">{errors.password.message}</p>
              )}
            </div>

            <Button type="submit" className="w-full" disabled={isSubmitting}>
              {isSubmitting && <Loader2 className="h-4 w-4 animate-spin" />}
              <span>{t('auth.submitRegister')}</span>
            </Button>
          </form>

          <p className="mt-6 text-center text-sm text-[var(--text-secondary)]">
            {t('auth.hasAccount')}{' '}
            <Link to="/login" className="font-medium text-[var(--text-primary)] underline underline-offset-4">
              {t('common.signIn')}
            </Link>
          </p>
        </div>
      </div>
    </div>
  )
}
