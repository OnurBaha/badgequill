using BadgeQuill.Domain.Entities;

namespace BadgeQuill.Application.Abstractions;

public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc, string JwtId);

public interface IJwtTokenService
{
    AccessTokenResult CreateAccessToken(User user);
}
