export type UserRole = 'PlatformAdmin' | 'OrgAdmin' | 'Approver' | 'Issuer'

export type TrustTier = 'Unverified' | 'DomainVerified' | 'OfficiallyVerified'

export type VerificationStatus = 'Valid' | 'Revoked' | 'Expired' | 'Tampered' | 'NotFound'

export type DocumentCategory = 'Certificate' | 'HrDocument' | 'Authorization' | 'WarrantyService'

export type DocumentStatus = 'Draft' | 'PendingApproval' | 'Issued' | 'Revoked' | 'Rejected'

export type TemplateOrientation = 'Landscape' | 'Portrait'

export type TemplateBaseStyle =
  | 'ClassicAcademic'
  | 'ModernMinimal'
  | 'CorporateAuth'
  | 'HrLetterhead'
  | 'CustomUpload'

export type BatchStatus =
  | 'Queued'
  | 'Processing'
  | 'PendingApproval'
  | 'Completed'
  | 'PartiallyCompleted'
  | 'Rejected'
  | 'Failed'

export type KybStatus = 'PendingReview' | 'Approved' | 'Rejected'

export type WebhookDeliveryStatus = 'Pending' | 'Delivered' | 'Retrying' | 'DeadLetter'

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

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

export interface OtpDispatchResponse {
  maskedEmail: string
  expiresAtUtc: string
  maxAttempts: number
}

export interface CorporateEmailConfirmedResponse {
  verifiedEmail: string
  verifiedAtUtc: string
  trustTier: TrustTier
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

export interface TemplateOverlayField {
  id: string
  token: string
  x: number
  y: number
  width: number
  fontSize: number
  fontWeight: 'normal' | 'semibold' | 'bold'
  color: string
  textAlign: 'left' | 'center' | 'right'
}

export interface TemplateSchemaField {
  key: string
  label: string
}

export interface TemplateVersionDto {
  id: string
  templateId: string
  versionNumber: number
  orientation: TemplateOrientation
  baseStyle: TemplateBaseStyle
  backgroundImagePath: string | null
  primarySignerId: string | null
  primarySignerSnapshotJson: string | null
  secondarySignerId: string | null
  secondarySignerSnapshotJson: string | null
  layoutConfigJson: string
  schemaFieldsJson: string
  createdAtUtc: string
}

export interface TemplateSummaryDto {
  id: string
  name: string
  category: DocumentCategory
  orientation: TemplateOrientation
  baseStyle: TemplateBaseStyle
  currentVersion: number
  defaultValidityDays: number | null
  isActive: boolean
  latestVersionId: string | null
  backgroundImagePath: string | null
  createdAtUtc: string
  updatedAtUtc: string | null
  latestLayoutConfigJson?: string | null
  latestSchemaFieldsJson?: string | null
  latestPrimarySignerSnapshotJson?: string | null
}

export interface TemplateDetailDto {
  id: string
  name: string
  category: DocumentCategory
  orientation: TemplateOrientation
  baseStyle: TemplateBaseStyle
  currentVersion: number
  defaultValidityDays: number | null
  isActive: boolean
  latestVersion: TemplateVersionDto
  createdAtUtc: string
  updatedAtUtc: string | null
}

export interface DocumentListItemDto {
  id: string
  documentCode: string
  category: DocumentCategory
  title: string
  recipientName: string
  recipientEmail: string | null
  status: DocumentStatus
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  revokedAtUtc: string | null
  batchId: string | null
  renewedFromDocumentId: string | null
  createdAtUtc: string
}

export interface DocumentDetailDto {
  id: string
  templateVersionId: string
  batchId: string | null
  renewedFromDocumentId: string | null
  renewedFromDocumentCode: string | null
  supersededByDocumentCode: string | null
  documentCode: string
  category: DocumentCategory
  title: string
  recipientName: string
  recipientEmail: string | null
  status: DocumentStatus
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  rejectionReason: string | null
  revokedAtUtc: string | null
  revocationReason: string | null
  metadataJson: string
  signingKeyId: string | null
  payloadSha256: string | null
  isPublicInWallet: boolean
  humanVerificationCount: number
  verifyUrl: string
  createdAtUtc: string
  updatedAtUtc: string | null
}

export interface BatchRowErrorItem {
  rowNumber: number
  error: string
}

export interface BatchSummaryDto {
  id: string
  templateVersionId: string
  batchName: string
  totalCount: number
  processedCount: number
  successCount: number
  failedCount: number
  status: BatchStatus
  errorSummaryJson: string | null
  createdAtUtc: string
  updatedAtUtc: string | null
}

export interface OrganizationProfileDto {
  id: string
  name: string
  slug: string
  legalEntityName: string | null
  taxNumber: string | null
  mersisNumber: string | null
  websiteDomain: string | null
  logoPath: string | null
  primaryColor: string
  trustTier: TrustTier
  dnsVerificationToken: string | null
  dnsVerifiedAtUtc: string | null
  domainEmailVerifiedAtUtc: string | null
  officiallyVerifiedAtUtc: string | null
  requireApprovalWorkflow: boolean
  enablePublicDirectory: boolean
  renewalReminderDaysJson: string
  activeSigningKeyId: string | null
  publicKeyFingerprintSha256: string | null
  hasEd25519Key: boolean
}

export interface DnsTokenResponse {
  domain: string
  recordType: string
  hostApex: string
  hostSubdomain: string
  expectedTxtValue: string
  alreadyVerified: boolean
}

export interface DnsVerificationResultDto {
  isVerified: boolean
  domain: string
  trustTier: TrustTier
  verifiedAtUtc: string | null
  observedTxtRecords: string[]
  message: string | null
}

export interface SigningKeyInfoDto {
  keyId: string
  publicKeyPem: string
  publicKeyFingerprintSha256: string
  jwksUrl: string
}

export interface KybRequestDto {
  id: string
  organizationId: string
  organizationName: string
  organizationSlug: string
  websiteDomain: string | null
  legalEntityName: string
  taxNumber: string
  taxOffice: string
  mersisNumber: string | null
  hasTaxCertificate: boolean
  hasAuthorizationLetter: boolean
  status: KybStatus
  reviewNote: string | null
  reviewedAtUtc: string | null
  createdAtUtc: string
}

export interface SignerDto {
  id: string
  fullName: string
  title: string
  signatureImagePath: string | null
  isDefault: boolean
  createdAtUtc: string
}

export interface TeamMemberDto {
  id: string
  fullName: string
  email: string
  role: UserRole
  isActive: boolean
  lastLoginAtUtc: string | null
  createdAtUtc: string
}

export interface ApiKeyDto {
  id: string
  name: string
  keyPrefix: string
  scopes: string[]
  lastUsedAtUtc: string | null
  expiresAtUtc: string | null
  isRevoked: boolean
  createdAtUtc: string
}

export interface CreatedApiKeyResponse {
  apiKey: ApiKeyDto
  plainTextKey: string
}

export interface WebhookEndpointDto {
  id: string
  url: string
  subscribedEvents: string[]
  isActive: boolean
  createdAtUtc: string
  updatedAtUtc: string | null
}

export interface CreatedWebhookEndpointResponse {
  endpoint: WebhookEndpointDto
  signingSecret: string
}

export interface WebhookDeliveryDto {
  id: string
  webhookEndpointId: string
  eventType: string
  attemptCount: number
  status: WebhookDeliveryStatus
  responseStatusCode: number | null
  lastError: string | null
  attemptedAtUtc: string | null
  nextRetryAtUtc: string | null
  createdAtUtc: string
}

export interface ProblemDetailsResponse {
  title?: string
  detail?: string
  status?: number
  code?: string
  errors?: Record<string, string[]>
  retryAfterSeconds?: number
}

export interface WalletProfileDto {
  id: string
  email: string
  publicSlug: string
  displayName: string
  headline: string | null
  isPublicProfileEnabled: boolean
  createdAtUtc: string
}

export interface WalletCredentialItemDto {
  documentId: string
  documentCode: string
  title: string
  category: string
  recipientName: string
  organizationName: string
  organizationSlug: string
  organizationTrustTier: TrustTier
  verifiedDomain: string | null
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  isExpired: boolean
  isPublicInWallet: boolean
  verifyUrl: string
}

export interface WalletOverviewResponse {
  profile: WalletProfileDto
  credentials: WalletCredentialItemDto[]
}

export interface WalletAuthResponse {
  accessToken: string
  expiresAtUtc: string
  profile: WalletProfileDto
}

export interface PublicWalletPortfolioResponse {
  publicSlug: string
  displayName: string
  headline: string | null
  credentialCount: number
  credentials: WalletCredentialItemDto[]
}

export interface DirectoryOrganizationHeaderDto {
  name: string
  slug: string
  legalEntityName: string | null
  websiteDomain: string | null
  primaryColor: string
  trustTier: TrustTier
  dnsVerified: boolean
}

export interface PublicDirectoryEntryDto {
  documentCode: string
  title: string
  recipientName: string
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  metadata: Record<string, unknown>
  verifyUrl: string
}

export interface PublicDirectoryResponse {
  organization: DirectoryOrganizationHeaderDto
  entries: PagedResult<PublicDirectoryEntryDto>
}

export interface BulkVerificationItemDto {
  documentCode: string
  verificationStatus: VerificationStatus
  isIntegrityValid: boolean
  title: string | null
  category: string | null
  recipientName: string | null
  issuerName: string | null
  issuerTrustTier: TrustTier | null
  issuedAtUtc: string | null
  expiresAtUtc: string | null
  revokedAtUtc: string | null
  verifyUrl: string | null
}

export interface BulkVerificationResponse {
  totalRequested: number
  validCount: number
  expiredCount: number
  revokedCount: number
  tamperedCount: number
  notFoundCount: number
  verifiedAtUtc: string
  results: BulkVerificationItemDto[]
}

export type FraudReportStatus = 'Open' | 'Reviewed' | 'Dismissed'

export interface FraudReportDto {
  id: string
  issuedDocumentId: string | null
  organizationId: string | null
  attemptedCode: string
  reasonCategory: string
  details: string
  reporterEmail: string | null
  status: FraudReportStatus
  reviewedAtUtc: string | null
  resolutionNote: string | null
  createdAtUtc: string
}

export interface SecurityAlertsOverviewDto {
  openFraudReportsCount: number
  notFoundAttemptsLast24Hours: number
  suspiciousIpBurstsLast24Hours: number
  hasActiveAnomalyAlert: boolean
  evaluatedAtUtc: string
}

export interface HistoricalImportCsvResultDto {
  totalRows: number
  importedCount: number
  failedCount: number
  importedDocumentCodes: string[]
  errors: Array<{ rowNumber: number; error: string }>
}
