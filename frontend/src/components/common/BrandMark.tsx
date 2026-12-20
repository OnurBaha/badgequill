import { ShieldCheck } from 'lucide-react'
import { brandConfig } from '@/config/brand'
import { cn } from '@/lib/utils'

export function BrandMark({ compact = false, className }: { compact?: boolean; className?: string }) {
  return (
    <span className={cn('inline-flex items-center gap-2.5 select-none', className)}>
      <span className="flex h-7 w-7 items-center justify-center rounded-md bg-slate-900 text-white dark:bg-slate-100 dark:text-slate-950">
        <ShieldCheck className="h-4 w-4" strokeWidth={2.2} />
      </span>
      {!compact && (
        <span className="text-[15px] font-semibold tracking-tight text-[var(--text-primary)]">
          {brandConfig.brandName}
        </span>
      )}
    </span>
  )
}
