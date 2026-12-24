using Identity.Application.Exceptions;
using Identity.Application.Interfaces;
using Identity.Application.Models;
using Identity.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace Identity.Infrastructure.Services;

public sealed class UserAccountService : IUserAccountService
{
    private const string CustomerRole = "Customer";

    private readonly UserManager<ApplicationUser> _userManager;

    public UserAccountService(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<UserAccount> CreateUserAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var existingUser = await _userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            throw new AccountConflictException("An account with this email already exists.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var user = new ApplicationUser
        {
            Email = email,
            UserName = email
        };

        var createResult = await _userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(error =>
                    error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                throw new AccountConflictException("An account with this email already exists.");
            }

            throw new InvalidOperationException(
                $"Failed to create the account: {FormatErrors(createResult.Errors)}");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var roleResult = await _userManager.AddToRoleAsync(user, CustomerRole);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to assign the Customer role: {FormatErrors(roleResult.Errors)}");
        }

        return MapUser(user);
    }

    public async Task<UserAccount?> ValidateCredentialsAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var passwordIsValid = await _userManager.CheckPasswordAsync(user, password);
        return passwordIsValid ? MapUser(user) : null;
    }

    public async Task<IReadOnlyCollection<string>> GetRolesAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return Array.Empty<string>();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var roles = await _userManager.GetRolesAsync(user);
        return roles.ToArray();
    }

    public async Task<UserAccount?> GetByIdAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _userManager.FindByIdAsync(userId);
        return user is null ? null : MapUser(user);
    }

    private static UserAccount MapUser(ApplicationUser user)
    {
        return new UserAccount
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty
        };
    }

    private static string FormatErrors(IEnumerable<IdentityError> errors)
    {
        return string.Join("; ", errors.Select(error => error.Description));
    }
}
