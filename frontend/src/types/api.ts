export type UserRole = 'PlatformAdmin' | 'OrgAdmin' | 'Approver' | 'Issuer'

export type TrustTier = 'Unverified' | 'DomainVerified' | 'OfficiallyVerified'

export type VerificationStatus = 'Valid' | 'Revoked' | 'Expired' | 'Tampered' | 'NotFound'

export type DocumentCategory = 'Certificate' | 'HrDocument' | 'Authorization' | 'WarrantyService'

export interface OrganizationSummaryDto {
  id: string
  name: string
  slug: string
  websiteDomain: string | null
  trustTier: TrustTier
  dnsVerified: boolean
  domainEmailVerified: boolean
  requireApprovalWorkflow: boolean
}

export interface CurrentUserDto {
  id: string
  fullName: string
  email: string
  role: UserRole
  organizationId: string | null
  organization: OrganizationSummaryDto | null
}

export interface AuthTokensResponse {
  accessToken: string
  accessTokenExpiresAtUtc: string
  refreshToken: string
  refreshTokenExpiresAtUtc: string
  user: CurrentUserDto
}

export interface PublicDocumentDetailsDto {
  title: string
  category: DocumentCategory | string
  recipientName: string
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  lifecycleStatus: string
  revokedAtUtc: string | null
  revocationReason: string | null
  metadata: Record<string, unknown>
  verifyUrl: string
  proofJsonUrl: string
}

export interface PublicIssuerDto {
  name: string
  slug: string
  legalEntityName: string | null
  websiteDomain: string | null
  logoPath: string | null
  primaryColor: string
  trustTier: TrustTier
  dnsVerified: boolean
  domainEmailVerified: boolean
  officiallyVerifiedAtUtc: string | null
  jwksUrl: string
}

export interface IntegrityProofDto {
  signingKeyId: string | null
  payloadSha256: string | null
  contentHashMatches: boolean
  hmacSignatureValid: boolean
  ed25519SignatureValid: boolean
  statusSignatureValid: boolean
  ed25519PublicKeyFingerprint: string | null
  signatureAlgorithms: string
}

export interface RenewalChainDto {
  renewedFromDocumentCode: string | null
  supersededByDocumentCode: string | null
}

export interface PublicVerificationResponse {
  documentCode: string
  verificationStatus: VerificationStatus
  isIntegrityValid: boolean
  integrityFailureReason: string | null
  document: PublicDocumentDetailsDto | null
  issuer: PublicIssuerDto | null
  cryptographicProof: IntegrityProofDto | null
  renewalChain: RenewalChainDto | null
  humanVerificationCount: number
  verifiedAtUtc: string
}

export interface AnalyticsKpiDto {
  totalDocuments: number
  activeValidDocuments: number
  pendingApprovalDocuments: number
  revokedDocuments: number
  expiredDocuments: number
  expiringWithin30Days: number
  humanScansLast30Days: number
  botScansLast30Days: number
}

export interface DailyScanTrendPointDto {
  date: string
  humanScans: number
  botScans: number
}

export interface TopVerifiedDocumentDto {
  documentId: string
  documentCode: string
  title: string
  recipientName: string
  humanScanCount: number
}

export interface ExpiringDocumentItemDto {
  documentId: string
  documentCode: string
  title: string
  recipientName: string
  category: string
  expiresAtUtc: string
  daysRemaining: number
}

export interface RecentAuditItemDto {
  id: string
  action: string
  entityType: string
  entityId: string
  createdAtUtc: string
}

export interface AnalyticsOverviewDto {
  kpis: AnalyticsKpiDto
  categoryBreakdown: Record<string, number>
  dailyScanTrend: DailyScanTrendPointDto[]
  topVerifiedDocuments: TopVerifiedDocumentDto[]
  expiringSoonDocuments: ExpiringDocumentItemDto[]
  recentAuditFeed: RecentAuditItemDto[]
}

export interface ProblemDetailsResponse {
  title?: string
  detail?: string
  status?: number
  code?: string
  errors?: Record<string, string[]>
  retryAfterSeconds?: number
}
