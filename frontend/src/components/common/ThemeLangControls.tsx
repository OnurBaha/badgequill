import { Globe, Moon, Sun } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { useTheme } from '@/theme/ThemeContext'
import { useI18n } from '@/i18n/I18nContext'

export function ThemeLangControls() {
  const { theme, toggleTheme } = useTheme()
  const { locale, toggleLocale, t } = useI18n()

  return (
    <div className="flex items-center gap-1">
      <Button
        type="button"
        variant="ghost"
        size="sm"
        onClick={toggleLocale}
        aria-label={t('common.language')}
        className="h-8 px-2 font-mono text-xs uppercase"
      >
        <Globe className="h-3.5 w-3.5" />
        <span>{locale}</span>
      </Button>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        onClick={toggleTheme}
        aria-label={theme === 'dark' ? t('common.lightMode') : t('common.darkMode')}
        className="h-8 w-8"
      >
        {theme === 'dark' ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
      </Button>
    </div>
  )
}
