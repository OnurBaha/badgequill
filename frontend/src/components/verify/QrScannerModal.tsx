import { useEffect, useRef, useState } from 'react'
import jsQR from 'jsqr'
import { CameraOff, Loader2, QrCode } from 'lucide-react'
import { toast } from 'sonner'
import { brandConfig } from '@/config/brand'
import { useI18n } from '@/i18n/I18nContext'
import { extractVerificationCodeFromScan } from '@/lib/utils'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

interface QrScannerModalProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  onCodeDetected: (code: string) => void
}

export function QrScannerModal({ open, onOpenChange, onCodeDetected }: QrScannerModalProps) {
  const { t } = useI18n()
  const videoRef = useRef<HTMLVideoElement | null>(null)
  const canvasRef = useRef<HTMLCanvasElement | null>(null)
  const [status, setStatus] = useState<'starting' | 'scanning' | 'denied'>('starting')
  const [manualCode, setManualCode] = useState('')

  useEffect(() => {
    if (!open) {
      return
    }

    let cancelled = false
    let rafId = 0
    let stream: MediaStream | null = null

    const stopMedia = () => {
      if (rafId) {
        cancelAnimationFrame(rafId)
      }
      if (stream) {
        for (const track of stream.getTracks()) {
          track.stop()
        }
        stream = null
      }
    }

    const startCamera = async () => {
      setStatus('starting')
      if (!navigator.mediaDevices?.getUserMedia) {
        setStatus('denied')
        return
      }

      try {
        stream = await navigator.mediaDevices.getUserMedia({
          video: { facingMode: { ideal: 'environment' } },
          audio: false,
        })

        if (cancelled) {
          stopMedia()
          return
        }

        const video = videoRef.current
        if (!video) {
          stopMedia()
          return
        }

        video.srcObject = stream
        video.setAttribute('playsinline', 'true')
        await video.play()
        setStatus('scanning')

        const tick = () => {
          if (cancelled) return
          const v = videoRef.current
          const canvas = canvasRef.current
          if (v && canvas && v.readyState === v.HAVE_ENOUGH_DATA && v.videoWidth > 0) {
            canvas.width = v.videoWidth
            canvas.height = v.videoHeight
            const ctx = canvas.getContext('2d', { willReadFrequently: true })
            if (ctx) {
              ctx.drawImage(v, 0, 0, canvas.width, canvas.height)
              const imageData = ctx.getImageData(0, 0, canvas.width, canvas.height)
              const decoded = jsQR(imageData.data, imageData.width, imageData.height, {
                inversionAttempts: 'dontInvert',
              })
              if (decoded?.data) {
                const code = extractVerificationCodeFromScan(decoded.data)
                if (code) {
                  stopMedia()
                  toast.success(`${t('scanner.detected')}: ${code}`)
                  onOpenChange(false)
                  onCodeDetected(code)
                  return
                }
              }
            }
          }
          rafId = requestAnimationFrame(tick)
        }

        rafId = requestAnimationFrame(tick)
      } catch {
        if (!cancelled) {
          setStatus('denied')
        }
      }
    }

    void startCamera()

    return () => {
      cancelled = true
      stopMedia()
    }
  }, [open, onCodeDetected, onOpenChange, t])

  const handleManualSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    const code = extractVerificationCodeFromScan(manualCode)
    if (!code) return
    onOpenChange(false)
    onCodeDetected(code)
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <QrCode className="h-4 w-4" />
            <span>{t('scanner.title')}</span>
          </DialogTitle>
          <DialogDescription>{t('scanner.subtitle')}</DialogDescription>
        </DialogHeader>

        <div className="space-y-4">
          <div className="relative aspect-[4/3] w-full overflow-hidden rounded-md border border-[var(--border-hairline)] bg-slate-950">
            <video
              ref={videoRef}
              muted
              playsInline
              className={status === 'scanning' ? 'h-full w-full object-cover' : 'hidden'}
            />
            <canvas ref={canvasRef} className="hidden" />

            {status === 'scanning' && (
              <div className="pointer-events-none absolute inset-0 flex items-center justify-center">
                <div className="h-44 w-44 rounded-lg border-2 border-emerald-400/90 shadow-[0_0_0_9999px_rgba(2,6,23,0.45)]" />
              </div>
            )}

            {status === 'starting' && (
              <div className="flex h-full flex-col items-center justify-center gap-2 text-xs text-slate-300">
                <Loader2 className="h-5 w-5 animate-spin" />
                <span>{t('scanner.startingCamera')}</span>
              </div>
            )}

            {status === 'denied' && (
              <div className="flex h-full flex-col items-center justify-center gap-2 px-6 text-center text-xs text-slate-300">
                <CameraOff className="h-6 w-6 text-slate-400" />
                <p>{t('scanner.permissionDenied')}</p>
              </div>
            )}
          </div>

          <form onSubmit={handleManualSubmit} className="space-y-2 border-t border-[var(--border-hairline)] pt-4">
            <Label htmlFor="manual-qr-code">{t('scanner.manualFallbackLabel')}</Label>
            <div className="flex gap-2">
              <Input
                id="manual-qr-code"
                value={manualCode}
                onChange={(e) => setManualCode(e.target.value)}
                placeholder={brandConfig.sampleValidCode}
                className="font-mono uppercase"
              />
              <Button type="submit" disabled={!manualCode.trim()}>
                {t('common.verify')}
              </Button>
            </div>
          </form>
        </div>
      </DialogContent>
    </Dialog>
  )
}
