using Microsoft.AspNetCore.Identity;

namespace Identity.Infrastructure.Identity;

public sealed class IdentitySeeder
{
    private static readonly string[] Roles = ["Admin", "Customer"];

    private readonly RoleManager<IdentityRole> _roleManager;

    public IdentitySeeder(RoleManager<IdentityRole> roleManager)
    {
        _roleManager = roleManager;
    }

    public async Task SeedRolesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var roleName in Roles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await _roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var result = await _roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
            {
                var errors = string.Join("; ", result.Errors.Select(error => error.Description));
                throw new InvalidOperationException(
                    $"Failed to create the '{roleName}' role: {errors}");
            }
        }
    }
}
