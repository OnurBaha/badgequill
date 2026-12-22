namespace BadgeQuill.Core.Constants;

public static class CustomClaimTypes
{
    public const string UserId = "sub";
    public const string OrganizationId = "org_id";
    public const string Role = "role";
    public const string Email = "email";
    public const string FullName = "name";
    public const string JwtId = "jti";
    public const string TokenType = "token_type";
    public const string WalletEmail = "wallet_email";
}

public static class WalletAuthDefaults
{
    public const string PolicyName = "RecipientWalletPolicy";
    public const string TokenTypeValue = "recipient_wallet";
    public const string RoleValue = "RecipientWallet";
}
