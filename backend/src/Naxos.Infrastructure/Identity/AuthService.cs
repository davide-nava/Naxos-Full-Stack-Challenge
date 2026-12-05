using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Infrastructure.Identity;

/// <summary>Adds the application role as a claim so that <c>[Authorize(Roles=...)]</c> works.</summary>
internal sealed class AppClaimsPrincipalFactory(UserManager<User> manager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<User>(manager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(User user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        return identity;
    }
}

/// <summary>ASP.NET Core Identity backed implementation of <see cref="IAuthService"/>.</summary>
internal sealed class AuthService(UserManager<User> users, SignInManager<User> signIn, TimeProvider clock) : IAuthService
{
    public async Task<AuthResult> RegisterAsync(string email, string password, string fullName, UserRole role, CancellationToken ct)
    {
        if (await users.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            FullName = fullName,
            Role = role,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new BadRequestException(string.Join(' ', result.Errors.Select(e => e.Description)));
        }

        await signIn.SignInAsync(user, isPersistent: true);
        return new AuthResult(user.Id, email, fullName, role);
    }

    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            throw new UnauthorizedAppException("Invalid email or password.");
        }

        var result = await signIn.PasswordSignInAsync(user, password, isPersistent: true, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            throw new UnauthorizedAppException("Account temporarily locked after too many failed attempts.");
        }

        return result.Succeeded
            ? new AuthResult(user.Id, user.Email!, user.FullName, user.Role)
            : throw new UnauthorizedAppException("Invalid email or password.");
    }

    public Task LogoutAsync() => signIn.SignOutAsync();
}
