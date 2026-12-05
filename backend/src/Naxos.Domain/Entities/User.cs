using Microsoft.AspNetCore.Identity;
using Naxos.Domain.Enums;

namespace Naxos.Domain.Entities;

/// <summary>
/// Platform user. Extends the ASP.NET Core Identity user so that a single <c>Users</c> table
/// holds credentials and profile data (pragmatic trade-off: no separate profile table).
/// </summary>
public class User : IdentityUser<Guid>
{
    /// <summary>Display name.</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>Role of the user (client or professional).</summary>
    public UserRole Role { get; set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; set; }
}
