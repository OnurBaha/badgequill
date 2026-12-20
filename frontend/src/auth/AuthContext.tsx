import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react'
import { toast } from 'sonner'
import { apiRequest, setOnSessionExpired, tokenStorage } from '@/lib/api'
import { useI18n } from '@/i18n/I18nContext'
import type { AuthTokensResponse, CurrentUserDto } from '@/types/api'

export interface LoginPayload {
  email: string
  password: string
}

export interface RegisterPayload {
  organizationName: string
  organizationSlug?: string
  websiteDomain?: string
  fullName: string
  email: string
  password: string
}

interface AuthContextValue {
  user: CurrentUserDto | null
  isLoading: boolean
  isAuthenticated: boolean
  login: (payload: LoginPayload) => Promise<CurrentUserDto>
  register: (payload: RegisterPayload) => Promise<CurrentUserDto>
  logout: () => Promise<void>
  refreshUser: () => Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const { t } = useI18n()
  const [user, setUser] = useState<CurrentUserDto | null>(null)
  const [isLoading, setIsLoading] = useState<boolean>(() => Boolean(tokenStorage.getAccessToken()))

  const refreshUser = useCallback(async () => {
    const token = tokenStorage.getAccessToken()
    if (!token) {
      setUser(null)
      setIsLoading(false)
      return
    }

    try {
      const me = await apiRequest<CurrentUserDto>('/api/auth/me')
      setUser(me)
    } catch {
      tokenStorage.clear()
      setUser(null)
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    setOnSessionExpired(() => {
      setUser(null)
      toast.error(t('auth.sessionExpired'))
    })
  }, [t])

  useEffect(() => {
    void refreshUser()
  }, [refreshUser])

  const login = useCallback(async (payload: LoginPayload): Promise<CurrentUserDto> => {
    const response = await apiRequest<AuthTokensResponse>('/api/auth/login', {
      method: 'POST',
      body: payload,
      authenticated: false,
    })
    tokenStorage.setTokens(response.accessToken, response.refreshToken)
    setUser(response.user)
    return response.user
  }, [])

  const register = useCallback(async (payload: RegisterPayload): Promise<CurrentUserDto> => {
    const response = await apiRequest<AuthTokensResponse>('/api/auth/register', {
      method: 'POST',
      body: payload,
      authenticated: false,
    })
    tokenStorage.setTokens(response.accessToken, response.refreshToken)
    setUser(response.user)
    return response.user
  }, [])

  const logout = useCallback(async () => {
    const refreshToken = tokenStorage.getRefreshToken()
    tokenStorage.clear()
    setUser(null)
    if (refreshToken) {
      try {
        await apiRequest('/api/auth/logout', {
          method: 'POST',
          body: { refreshToken },
          authenticated: false,
        })
      } catch {
        // Best-effort remote revocation
      }
    }
  }, [])

  const value = useMemo<AuthContextValue>(
    () => ({
      user,
      isLoading,
      isAuthenticated: Boolean(user),
      login,
      register,
      logout,
      refreshUser,
    }),
    [user, isLoading, login, register, logout, refreshUser],
  )

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext)
  if (!ctx) {
    throw new Error('useAuth must be used within AuthProvider')
  }
  return ctx
}
