import * as React from 'react'
import { cn } from '@/lib/utils'

interface SwitchProps {
  id?: string
  checked: boolean
  onCheckedChange: (checked: boolean) => void
  disabled?: boolean
  ariaLabel?: string
}

export const Switch = React.forwardRef<HTMLButtonElement, SwitchProps>(
  ({ id, checked, onCheckedChange, disabled, ariaLabel }, ref) => {
    return (
      <button
        ref={ref}
        id={id}
        type="button"
        role="switch"
        aria-checked={checked}
        aria-label={ariaLabel}
        disabled={disabled}
        onClick={() => onCheckedChange(!checked)}
        className={cn(
          'relative inline-flex h-5 w-9 shrink-0 items-center rounded-full border transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-slate-900/20 disabled:cursor-not-allowed disabled:opacity-50 cursor-pointer',
          checked
            ? 'border-slate-900 bg-slate-900 dark:border-slate-100 dark:bg-slate-100'
            : 'border-[var(--border-strong)] bg-[var(--bg-muted)]',
        )}
      >
        <span
          className={cn(
            'pointer-events-none block h-3.5 w-3.5 rounded-full transition-transform',
            checked
              ? 'translate-x-4 bg-white dark:bg-slate-950'
              : 'translate-x-0.5 bg-slate-500 dark:bg-slate-400',
          )}
        />
      </button>
    )
  },
)
Switch.displayName = 'Switch'
