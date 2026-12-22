using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BadgeQuill.Infrastructure.Security;

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly IDateTimeProvider _dateTimeProvider;

    public JwtTokenService(IOptions<JwtOptions> options, IDateTimeProvider dateTimeProvider)
    {
        _options = options.Value;
        _dateTimeProvider = dateTimeProvider;
    }

    public AccessTokenResult CreateAccessToken(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(_options.SigningKey) || Encoding.UTF8.GetByteCount(_options.SigningKey) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be configured and at least 32 bytes (256 bits).");
        }

        var now = _dateTimeProvider.UtcNow;
        var expiresAtUtc = now.AddMinutes(_options.AccessTokenMinutes > 0 ? _options.AccessTokenMinutes : 15);
        var jwtId = Guid.CreateVersion7().ToString("N");

        var claims = new List<Claim>
        {
            new(CustomClaimTypes.UserId, user.Id.ToString()),
            new(CustomClaimTypes.Email, user.Email),
            new(CustomClaimTypes.FullName, user.FullName),
            new(CustomClaimTypes.Role, user.Role.ToString()),
            new(CustomClaimTypes.JwtId, jwtId)
        };

        if (user.OrganizationId.HasValue)
        {
            claims.Add(new(CustomClaimTypes.OrganizationId, user.OrganizationId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            NotBefore = now,
            IssuedAt = now,
            Expires = expiresAtUtc,
            SigningCredentials = credentials
        };

        var handler = new JwtSecurityTokenHandler();
        var securityToken = handler.CreateToken(descriptor);
        var serialized = handler.WriteToken(securityToken);

        return new AccessTokenResult(serialized, expiresAtUtc, jwtId);
    }

    public AccessTokenResult CreateWalletAccessToken(RecipientWalletProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (string.IsNullOrWhiteSpace(_options.SigningKey) || Encoding.UTF8.GetByteCount(_options.SigningKey) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be configured and at least 32 bytes (256 bits).");
        }

        var now = _dateTimeProvider.UtcNow;
        var expiresAtUtc = now.AddMinutes(60);
        var jwtId = Guid.CreateVersion7().ToString("N");

        var claims = new List<Claim>
        {
            new(CustomClaimTypes.UserId, profile.Id.ToString()),
            new(CustomClaimTypes.Email, profile.Email),
            new(CustomClaimTypes.WalletEmail, profile.NormalizedEmail),
            new(CustomClaimTypes.FullName, profile.DisplayName),
            new(CustomClaimTypes.Role, WalletAuthDefaults.RoleValue),
            new(CustomClaimTypes.TokenType, WalletAuthDefaults.TokenTypeValue),
            new(CustomClaimTypes.JwtId, jwtId)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            NotBefore = now,
            IssuedAt = now,
            Expires = expiresAtUtc,
            SigningCredentials = credentials
        };

        var handler = new JwtSecurityTokenHandler();
        var securityToken = handler.CreateToken(descriptor);
        return new AccessTokenResult(handler.WriteToken(securityToken), expiresAtUtc, jwtId);
    }
}
