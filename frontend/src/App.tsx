import { lazy, Suspense } from 'react'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { Toaster } from 'sonner'
import { ThemeProvider, useTheme } from '@/theme/ThemeContext'
import { I18nProvider } from '@/i18n/I18nContext'
import { AuthProvider } from '@/auth/AuthContext'
import { AppShell } from '@/components/layout/AppShell'
import { Skeleton } from '@/components/ui/skeleton'
import { LandingPage } from '@/pages/LandingPage'
import { VerifyPage } from '@/pages/VerifyPage'
import { LoginPage } from '@/pages/LoginPage'
import { RegisterPage } from '@/pages/RegisterPage'

const DashboardPage = lazy(() => import('@/pages/DashboardPage').then((m) => ({ default: m.DashboardPage })))
const DocumentsPage = lazy(() => import('@/pages/DocumentsPage').then((m) => ({ default: m.DocumentsPage })))
const TemplatesPage = lazy(() => import('@/pages/TemplatesPage').then((m) => ({ default: m.TemplatesPage })))
const TemplateEditorPage = lazy(() =>
  import('@/pages/TemplateEditorPage').then((m) => ({ default: m.TemplateEditorPage })),
)
const TrustCenterPage = lazy(() => import('@/pages/TrustCenterPage').then((m) => ({ default: m.TrustCenterPage })))
const IntegrationsPage = lazy(() =>
  import('@/pages/IntegrationsPage').then((m) => ({ default: m.IntegrationsPage })),
)
const SettingsPage = lazy(() => import('@/pages/SettingsPage').then((m) => ({ default: m.SettingsPage })))
const AdminKybPage = lazy(() => import('@/pages/AdminKybPage').then((m) => ({ default: m.AdminKybPage })))
const WalletPage = lazy(() => import('@/pages/WalletPage').then((m) => ({ default: m.WalletPage })))
const PublicPortfolioPage = lazy(() =>
  import('@/pages/PublicPortfolioPage').then((m) => ({ default: m.PublicPortfolioPage })),
)
const PublicDirectoryPage = lazy(() =>
  import('@/pages/PublicDirectoryPage').then((m) => ({ default: m.PublicDirectoryPage })),
)
const BulkVerifyPage = lazy(() => import('@/pages/BulkVerifyPage').then((m) => ({ default: m.BulkVerifyPage })))

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      retry: 1,
    },
  },
})

function ThemedToaster() {
  const { theme } = useTheme()
  return <Toaster theme={theme} position="top-right" richColors closeButton />
}

function PageFallback() {
  return (
    <div className="space-y-4">
      <Skeleton className="h-8 w-56" />
      <Skeleton className="h-48 w-full" />
    </div>
  )
}

export function App() {
  return (
    <ThemeProvider>
      <I18nProvider>
        <QueryClientProvider client={queryClient}>
          <AuthProvider>
            <BrowserRouter>
              <Routes>
                <Route path="/" element={<LandingPage />} />
                <Route path="/verify/:code" element={<VerifyPage />} />
                <Route
                  path="/wallet"
                  element={
                    <Suspense fallback={<PageFallback />}>
                      <WalletPage />
                    </Suspense>
                  }
                />
                <Route
                  path="/u/:slug"
                  element={
                    <Suspense fallback={<PageFallback />}>
                      <PublicPortfolioPage />
                    </Suspense>
                  }
                />
                <Route
                  path="/directory/:orgSlug"
                  element={
                    <Suspense fallback={<PageFallback />}>
                      <PublicDirectoryPage />
                    </Suspense>
                  }
                />
                <Route
                  path="/bulk-verify"
                  element={
                    <Suspense fallback={<PageFallback />}>
                      <BulkVerifyPage />
                    </Suspense>
                  }
                />
                <Route path="/login" element={<LoginPage />} />
                <Route path="/register" element={<RegisterPage />} />

                <Route element={<AppShell />}>
                  <Route
                    path="/dashboard"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <DashboardPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/documents"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <DocumentsPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/templates"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <TemplatesPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/templates/:id/edit"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <TemplateEditorPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/trust"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <TrustCenterPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/integrations"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <IntegrationsPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/settings"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <SettingsPage />
                      </Suspense>
                    }
                  />
                  <Route
                    path="/admin/kyb"
                    element={
                      <Suspense fallback={<PageFallback />}>
                        <AdminKybPage />
                      </Suspense>
                    }
                  />
                </Route>

                <Route path="*" element={<Navigate to="/" replace />} />
              </Routes>
            </BrowserRouter>
            <ThemedToaster />
          </AuthProvider>
        </QueryClientProvider>
      </I18nProvider>
    </ThemeProvider>
  )
}
