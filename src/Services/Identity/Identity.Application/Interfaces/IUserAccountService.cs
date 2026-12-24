using Identity.Application.Models;

namespace Identity.Application.Interfaces;

public interface IUserAccountService
{
    /// <summary>
    /// Creates an account and returns it on success.
    /// </summary>
    /// <exception cref="Identity.Application.Exceptions.AccountConflictException">
    /// Thrown when the email or account conflicts with an existing account.
    /// </exception>
    /// <remarks>Unexpected failures propagate normally.</remarks>
    Task<UserAccount> CreateUserAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default);

    Task<UserAccount?> ValidateCredentialsAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> GetRolesAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<UserAccount?> GetByIdAsync(
        string userId,
        CancellationToken cancellationToken = default);
}
