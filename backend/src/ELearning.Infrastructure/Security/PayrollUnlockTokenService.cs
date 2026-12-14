using System.Security.Claims;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ELearning.Infrastructure.Security;

/// <summary>
/// Token mở khóa trang lương (D-67): JWT HS256 với audience riêng, nên không dùng thay access token được và ngược lại.
/// </summary>
public sealed class PayrollUnlockTokenService(IOptions<JwtOptions> options, TimeProvider time) : IPayrollUnlockTokenService
{
    private const string Audience = "payroll-unlock";
    private const string StampClaim = "pstamp";

    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken Create(Guid userId, Guid stamp, TimeSpan lifetime)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expires = now.Add(lifetime);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(StampClaim, stamp.ToString("N")),
            ]),
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(TokenService.CreateSigningKey(_options.SigningKey), SecurityAlgorithms.HmacSha256),
        };

        return new AccessToken(_handler.CreateToken(descriptor), expires);
    }

    public async Task<Guid?> ReadStampAsync(string token, Guid userId)
    {
        var result = await _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = _options.Issuer,
            ValidAudience = Audience,
            IssuerSigningKey = TokenService.CreateSigningKey(_options.SigningKey),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            LifetimeValidator = (_, expires, _, _) => expires > time.GetUtcNow().UtcDateTime,
        });

        return result.IsValid
            && result.Claims.TryGetValue(JwtRegisteredClaimNames.Sub, out var sub)
            && string.Equals(sub as string, userId.ToString(), StringComparison.Ordinal)
            && result.Claims.TryGetValue(StampClaim, out var value)
            && Guid.TryParse(value as string, out var stamp)
                ? stamp
                : null;
    }
}
