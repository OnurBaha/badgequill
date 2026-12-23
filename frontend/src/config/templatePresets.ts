import { parseJsonSafe } from '@/lib/utils'
import type {
  DocumentCategory,
  TemplateBaseStyle,
  TemplateOrientation,
  TemplateSchemaField,
} from '@/types/api'

export type PresetThemeId =
  | 'royal-prestige'
  | 'swiss-editorial'
  | 'obsidian-platinum'
  | 'official-guilloche'
  | 'executive-letterhead'
  | 'emerald-accreditation'
  | 'crimson-honor'
  | 'arctic-calibration'
  | 'midnight-cyber'
  | 'minimal-atelier'

export type PresetFinish = 'light' | 'dark'

export interface TemplatePresetDefinition {
  id: PresetThemeId
  finish: PresetFinish
  defaultCategory: DocumentCategory
  defaultOrientation: TemplateOrientation
  baseStyle: TemplateBaseStyle
  defaultAccent: string
  swatches: readonly string[]
  defaultValidityDays: number | null
  defaultSchemaFields: readonly TemplateSchemaField[]
  sampleTitleTr: string
  sampleTitleEn: string
  sampleSecondaryTitle?: string
  sampleRecipient: string
  sampleMetadata: ReadonlyArray<{ label: string; value: string }>
}

export const TEMPLATE_PRESETS: readonly TemplatePresetDefinition[] = [
  {
    id: 'royal-prestige',
    finish: 'light',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Landscape',
    baseStyle: 'ClassicAcademic',
    defaultAccent: '#C6A15B',
    swatches: ['#C6A15B', '#B4883E', '#1D4ED8', '#0F766E', '#7F1D1D'],
    defaultValidityDays: null,
    defaultSchemaFields: [
      { key: 'courseHours', label: 'Eğitim Saati' },
      { key: 'grade', label: 'Başarı Derecesi' },
    ],
    sampleTitleTr: 'İleri Seviye .NET 10 ve PostgreSQL Mimarisi',
    sampleTitleEn: 'Advanced .NET 10 & PostgreSQL Architecture',
    sampleSecondaryTitle: 'Certificate of Technical Mastery',
    sampleRecipient: 'Ahmet Emre Çelik',
    sampleMetadata: [
      { label: 'Grade', value: 'Üstün Başarı (98)' },
      { label: 'Duration', value: '48 Saat • 12 Hafta' },
      { label: 'Issued', value: '16 Dec 2026' },
    ],
  },
  {
    id: 'swiss-editorial',
    finish: 'light',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Landscape',
    baseStyle: 'ModernMinimal',
    defaultAccent: '#10B981',
    swatches: ['#10B981', '#2563EB', '#0EA5E9', '#6366F1', '#D97706'],
    defaultValidityDays: null,
    defaultSchemaFields: [
      { key: 'programCode', label: 'Program Kodu' },
      { key: 'courseHours', label: 'Toplam Saat' },
    ],
    sampleTitleTr: 'Bulut Güvenliği ve Dağıtık Sistemler Mühendisliği',
    sampleTitleEn: 'Cloud Security & Distributed Systems Track',
    sampleRecipient: 'Selin Demirtaş',
    sampleMetadata: [
      { label: 'Program Code', value: 'NET10-PG16' },
      { label: 'Hours', value: '48 Accredited' },
      { label: 'Performance', value: 'Distinction' },
    ],
  },
  {
    id: 'obsidian-platinum',
    finish: 'dark',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Landscape',
    baseStyle: 'ModernMinimal',
    defaultAccent: '#E5C77B',
    swatches: ['#E5C77B', '#CBD5E1', '#34D399', '#60A5FA', '#F472B6'],
    defaultValidityDays: null,
    defaultSchemaFields: [
      { key: 'grade', label: 'Derece' },
      { key: 'cohort', label: 'Dönem' },
    ],
    sampleTitleTr: 'Yönetici Düzeyi Kurumsal Yazılım Mimarisi',
    sampleTitleEn: 'Executive Enterprise Architecture Program',
    sampleRecipient: 'Ahmet Emre Çelik',
    sampleMetadata: [
      { label: 'Grade', value: 'Üstün Başarı' },
      { label: 'Cohort', value: '2026 Q4 VIP' },
      { label: 'Issued', value: '16 Dec 2026' },
    ],
  },
  {
    id: 'official-guilloche',
    finish: 'light',
    defaultCategory: 'Authorization',
    defaultOrientation: 'Landscape',
    baseStyle: 'CorporateAuth',
    defaultAccent: '#0E2A47',
    swatches: ['#0E2A47', '#1E3A8A', '#065F46', '#7C2D12', '#18181B'],
    defaultValidityDays: 730,
    defaultSchemaFields: [
      { key: 'dealerCode', label: 'Yetkili Kod' },
      { key: 'region', label: 'Bölge' },
    ],
    sampleTitleTr: 'Ege Bölgesi Yetkili Uygulama & Servis Merkezi',
    sampleTitleEn: 'Authorized Regional Service & Training Center',
    sampleRecipient: 'Ege Profesyonel Akademi Ltd. Şti.',
    sampleMetadata: [
      { label: 'Dealer Code', value: 'EGE-018' },
      { label: 'Region', value: 'İzmir / Ege' },
      { label: 'Valid Until', value: '16 Dec 2028' },
      { label: 'Status', value: 'Active' },
    ],
  },
  {
    id: 'executive-letterhead',
    finish: 'light',
    defaultCategory: 'HrDocument',
    defaultOrientation: 'Portrait',
    baseStyle: 'HrLetterhead',
    defaultAccent: '#1E3A5F',
    swatches: ['#1E3A5F', '#0F172A', '#065F46', '#7F1D1D', '#3730A3'],
    defaultValidityDays: 365,
    defaultSchemaFields: [
      { key: 'hazardClass', label: 'Tehlike Sınıfı' },
      { key: 'department', label: 'Departman' },
    ],
    sampleTitleTr: '6331 Sayılı Kanun Temel İSG Eğitim Belgesi',
    sampleTitleEn: 'Occupational Health & Safety Compliance Record',
    sampleRecipient: 'Zeynep Arslan',
    sampleMetadata: [
      { label: 'Hazard Class', value: 'Çok Tehlikeli' },
      { label: 'Department', value: 'Üretim & Kalite' },
      { label: 'Valid Until', value: '16 Dec 2027' },
    ],
  },
  {
    id: 'emerald-accreditation',
    finish: 'light',
    defaultCategory: 'Authorization',
    defaultOrientation: 'Landscape',
    baseStyle: 'ClassicAcademic',
    defaultAccent: '#065F46',
    swatches: ['#065F46', '#047857', '#0F766E', '#1E3A5F', '#92400E'],
    defaultValidityDays: 730,
    defaultSchemaFields: [
      { key: 'accreditationNo', label: 'Akreditasyon No' },
      { key: 'scope', label: 'Kapsam' },
    ],
    sampleTitleTr: 'Uluslararası Kalite ve Eğitim Kurumu Akreditasyonu',
    sampleTitleEn: 'Institutional Quality & Partner Accreditation',
    sampleRecipient: 'Marmara Teknoloji Enstitüsü A.Ş.',
    sampleMetadata: [
      { label: 'Accreditation', value: 'ACR-2026-09' },
      { label: 'Scope', value: 'ISO 21001' },
      { label: 'Valid Until', value: '16 Dec 2028' },
    ],
  },
  {
    id: 'crimson-honor',
    finish: 'light',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Landscape',
    baseStyle: 'ClassicAcademic',
    defaultAccent: '#7F1D1D',
    swatches: ['#7F1D1D', '#6B1226', '#991B1B', '#0F1D3A', '#065F46'],
    defaultValidityDays: null,
    defaultSchemaFields: [
      { key: 'honors', label: 'Onur Derecesi' },
      { key: 'faculty', label: 'Program / Bölüm' },
    ],
    sampleTitleTr: 'Yüksek Başarı ve Akademik Mükemmeliyet Diploması',
    sampleTitleEn: 'Diploma of Academic Excellence & Honors',
    sampleRecipient: 'Dr. Elif Karahan',
    sampleMetadata: [
      { label: 'Honors', value: 'Summa Cum Laude' },
      { label: 'Track', value: 'Data Engineering' },
      { label: 'Issued', value: '16 Dec 2026' },
    ],
  },
  {
    id: 'arctic-calibration',
    finish: 'light',
    defaultCategory: 'WarrantyService',
    defaultOrientation: 'Portrait',
    baseStyle: 'ModernMinimal',
    defaultAccent: '#0C4A6E',
    swatches: ['#0C4A6E', '#0369A1', '#0E7490', '#1E3A8A', '#0F172A'],
    defaultValidityDays: 365,
    defaultSchemaFields: [
      { key: 'serialNumber', label: 'Seri Numarası' },
      { key: 'modelName', label: 'Cihaz Modeli' },
    ],
    sampleTitleTr: 'ISO/IEC 17025 Dijital Multimetre Kalibrasyon Sertifikası',
    sampleTitleEn: 'ISO/IEC 17025 Precision Calibration Certificate',
    sampleRecipient: 'Ege Savunma Elektronik A.Ş.',
    sampleMetadata: [
      { label: 'Serial No', value: 'FLK-87V-99214' },
      { label: 'Model', value: 'Fluke 87V True-RMS' },
      { label: 'Result', value: 'PASS (±0.02%)' },
    ],
  },
  {
    id: 'midnight-cyber',
    finish: 'dark',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Landscape',
    baseStyle: 'ModernMinimal',
    defaultAccent: '#38BDF8',
    swatches: ['#38BDF8', '#22D3EE', '#818CF8', '#34D399', '#F59E0B'],
    defaultValidityDays: 730,
    defaultSchemaFields: [
      { key: 'examScore', label: 'Sınav Puanı' },
      { key: 'clearance', label: 'Uzmanlık Seviyesi' },
    ],
    sampleTitleTr: 'Siber Savunma, Sıfır-Güven & Kriptografi Uzmanlığı',
    sampleTitleEn: 'Zero-Trust Cryptography & Cyber Defense Specialist',
    sampleRecipient: 'Mert Can Yılmaz',
    sampleMetadata: [
      { label: 'Score', value: '96 / 100' },
      { label: 'Level', value: 'Lead Architect' },
      { label: 'Issued', value: '16 Dec 2026' },
    ],
  },
  {
    id: 'minimal-atelier',
    finish: 'light',
    defaultCategory: 'Certificate',
    defaultOrientation: 'Portrait',
    baseStyle: 'ClassicAcademic',
    defaultAccent: '#18181B',
    swatches: ['#18181B', '#27272A', '#3F3F46', '#1E3A5F', '#5C0F20'],
    defaultValidityDays: null,
    defaultSchemaFields: [
      { key: 'edition', label: 'Edisyon' },
      { key: 'mentor', label: 'Program Lideri' },
    ],
    sampleTitleTr: 'Tasarım Sistemleri & Ürün Zanaati Ustalık Belgesi',
    sampleTitleEn: 'Design Systems & Digital Craft Fellowship',
    sampleRecipient: 'Deniz Aksoy',
    sampleMetadata: [
      { label: 'Edition', value: 'Winter 2026' },
      { label: 'Studio', value: 'Atelier Track' },
      { label: 'Issued', value: '16 Dec 2026' },
    ],
  },
] as const

export const PRESET_MAP: Record<PresetThemeId, TemplatePresetDefinition> = Object.fromEntries(
  TEMPLATE_PRESETS.map((p) => [p.id, p]),
) as Record<PresetThemeId, TemplatePresetDefinition>

export function isPresetThemeId(value: string | undefined | null): value is PresetThemeId {
  return Boolean(value && value in PRESET_MAP)
}

export function fallbackPresetForBaseStyle(baseStyle: TemplateBaseStyle): PresetThemeId {
  switch (baseStyle) {
    case 'ClassicAcademic':
      return 'royal-prestige'
    case 'CorporateAuth':
      return 'official-guilloche'
    case 'HrLetterhead':
      return 'executive-letterhead'
    default:
      return 'swiss-editorial'
  }
}

export interface ParsedPresetLayout {
  presetTheme: PresetThemeId
  accentColor: string
  bilingual: boolean
  secondaryTitle: string
}

export function parsePresetLayout(
  layoutConfigJson: string | null | undefined,
  baseStyle: TemplateBaseStyle,
): ParsedPresetLayout {
  const raw = parseJsonSafe<{
    presetTheme?: string
    accentColor?: string
    bilingual?: boolean
    secondaryTitle?: string
  }>(layoutConfigJson, {})

  const presetTheme = isPresetThemeId(raw.presetTheme)
    ? raw.presetTheme
    : fallbackPresetForBaseStyle(baseStyle)

  const def = PRESET_MAP[presetTheme]
  const validAccent =
    raw.accentColor && /^#[0-9a-fA-F]{6}$/.test(raw.accentColor)
      ? raw.accentColor
      : def.defaultAccent

  return {
    presetTheme,
    accentColor: validAccent,
    bilingual: Boolean(raw.bilingual),
    secondaryTitle: raw.secondaryTitle ?? '',
  }
}
