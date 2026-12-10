using Microsoft.AspNetCore.Identity;

namespace PosAccounting.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public class ApplicationRole : IdentityRole
{
    public ApplicationRole() { }
    public ApplicationRole(string name, string? description = null) : base(name) => Description = description;
    public string? Description { get; set; }
    /// <summary>Built-in roles cannot be deleted.</summary>
    public bool IsSystem { get; set; }
}
