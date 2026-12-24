using Identity.Application.Models;

namespace Identity.Application.Interfaces;

public interface IAccessTokenGenerator
{
    Task<AccessTokenResult> GenerateAccessTokenAsync(
        UserAccount user,
        IReadOnlyCollection<string> roles,
        CancellationToken cancellationToken = default);
}
