namespace BadgeQuill.Domain.Enums;

public enum TrustTier
{
    Unverified = 0,
    DomainVerified = 1,
    OfficiallyVerified = 2
}

public enum UserRole
{
    PlatformAdmin = 0,
    OrgAdmin = 1,
    Approver = 2,
    Issuer = 3
}

public enum KybStatus
{
    PendingReview = 0,
    Approved = 1,
    Rejected = 2
}

public enum DocumentCategory
{
    Certificate = 0,
    HrDocument = 1,
    Authorization = 2,
    WarrantyService = 3
}

public enum TemplateOrientation
{
    Landscape = 0,
    Portrait = 1
}

public enum TemplateBaseStyle
{
    ClassicAcademic = 0,
    ModernMinimal = 1,
    CorporateAuth = 2,
    HrLetterhead = 3,
    CustomUpload = 4
}

public enum BatchStatus
{
    Queued = 0,
    Processing = 1,
    PendingApproval = 2,
    Completed = 3,
    PartiallyCompleted = 4,
    Rejected = 5,
    Failed = 6
}

public enum DocumentStatus
{
    Draft = 0,
    PendingApproval = 1,
    Issued = 2,
    Revoked = 3,
    Rejected = 4
}

public enum VerificationResultStatus
{
    Valid = 0,
    Revoked = 1,
    Expired = 2,
    Tampered = 3,
    NotFound = 4
}

public enum VerificationSource
{
    QrScan = 0,
    DirectLink = 1,
    EmbedBadge = 2,
    Api = 3
}

public enum WebhookDeliveryStatus
{
    Pending = 0,
    Delivered = 1,
    Retrying = 2,
    DeadLetter = 3
}

public enum FraudReportStatus
{
    Open = 0,
    Reviewed = 1,
    Dismissed = 2
}
