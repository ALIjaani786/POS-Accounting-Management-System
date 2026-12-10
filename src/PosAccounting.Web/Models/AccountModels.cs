using System.ComponentModel.DataAnnotations;

namespace PosAccounting.Web.Models;

public class LoginViewModel
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Keep me signed in")] public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match."), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

public class UserListItem
{
    public string Id { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Roles { get; set; } = "";
    public bool IsActive { get; set; }
    public bool IsLockedOut { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

public class UserEditViewModel
{
    public string? Id { get; set; }
    [Required, StringLength(150), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Phone, Display(Name = "Phone")] public string? PhoneNumber { get; set; }
    [DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    [Display(Name = "Password")] public string? Password { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
    public List<string> SelectedRoles { get; set; } = new();
    public List<string> AvailableRoles { get; set; } = new();
}

public class ResetPasswordViewModel
{
    public string Id { get; set; } = "";
    public string? FullName { get; set; }
    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";
}

public class RolePermissionsViewModel
{
    public string RoleId { get; set; } = "";
    public string RoleName { get; set; } = "";
    public bool IsAdministrator { get; set; }
    public List<PermissionGroup> Groups { get; set; } = new();
    public List<int> Selected { get; set; } = new();
}

public record PermissionGroup(string Module, List<PermissionOption> Items);
public record PermissionOption(int Id, string Code, string Name, bool Granted);

public class RoleListItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public int Users { get; set; }
    public int Permissions { get; set; }
}

public class RoleEditViewModel
{
    public string? Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [StringLength(250)] public string? Description { get; set; }
}
