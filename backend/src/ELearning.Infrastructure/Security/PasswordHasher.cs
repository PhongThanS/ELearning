using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Identity;
using AspNetHasher = Microsoft.AspNetCore.Identity.PasswordHasher<ELearning.Domain.Identity.User>;
using AspNetResult = Microsoft.AspNetCore.Identity.PasswordVerificationResult;

namespace ELearning.Infrastructure.Security;

/// <summary>PBKDF2 qua PasswordHasher của ASP.NET Core Identity (docs/07-bao-mat.md mục 2).</summary>
internal sealed class PasswordHasher : IPasswordHasher
{
    private readonly AspNetHasher _inner = new();

    public string Hash(User user, string password) => _inner.HashPassword(user, password);

    public PasswordCheck Verify(User user, string password) =>
        string.IsNullOrEmpty(user.PasswordHash) ? PasswordCheck.Failed : VerifyHash(user, user.PasswordHash, password);

    public PasswordCheck VerifyHash(User user, string hash, string password) =>
        _inner.VerifyHashedPassword(user, hash, password) switch
        {
            AspNetResult.Success => PasswordCheck.Success,
            AspNetResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
            _ => PasswordCheck.Failed,
        };
}
