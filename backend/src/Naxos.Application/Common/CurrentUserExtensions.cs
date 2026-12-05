using Naxos.Application.Abstractions;
using Naxos.Domain.Enums;

namespace Naxos.Application.Common;

/// <summary>Guard helpers for authorization checks inside handlers.</summary>
public static class CurrentUserExtensions
{
    /// <summary>Returns the user id or throws 401.</summary>
    public static Guid RequireUserId(this ICurrentUser user) =>
        user.UserId ?? throw new UnauthorizedAppException("Authentication is required.");

    /// <summary>Returns the user id, ensuring the caller has the given role (403 otherwise).</summary>
    public static Guid RequireRole(this ICurrentUser user, UserRole role)
    {
        var id = user.RequireUserId();
        return user.Role == role
            ? id
            : throw new ForbiddenException($"This action requires the '{role}' role.");
    }
}
