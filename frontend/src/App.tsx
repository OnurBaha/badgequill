import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { Toaster } from 'sonner'
import { ThemeProvider, useTheme } from '@/theme/ThemeContext'
import { I18nProvider } from '@/i18n/I18nContext'
import { AuthProvider } from '@/auth/AuthContext'
import { AppShell } from '@/components/layout/AppShell'
import { LandingPage } from '@/pages/LandingPage'
import { VerifyPage } from '@/pages/VerifyPage'
import { LoginPage } from '@/pages/LoginPage'
import { RegisterPage } from '@/pages/RegisterPage'
import { DashboardPage } from '@/pages/DashboardPage'
import { WorkspacePlaceholderPage } from '@/pages/WorkspacePlaceholderPage'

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
                <Route path="/login" element={<LoginPage />} />
                <Route path="/register" element={<RegisterPage />} />

                <Route element={<AppShell />}>
                  <Route path="/dashboard" element={<DashboardPage />} />
                  <Route path="/documents" element={<WorkspacePlaceholderPage titleKey="common.documents" />} />
                  <Route path="/templates" element={<WorkspacePlaceholderPage titleKey="common.templates" />} />
                  <Route path="/trust" element={<WorkspacePlaceholderPage titleKey="common.trustCenter" />} />
                  <Route path="/integrations" element={<WorkspacePlaceholderPage titleKey="common.integrations" />} />
                  <Route path="/settings" element={<WorkspacePlaceholderPage titleKey="common.settings" />} />
                  <Route path="/admin/kyb" element={<WorkspacePlaceholderPage titleKey="common.adminKyb" />} />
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
