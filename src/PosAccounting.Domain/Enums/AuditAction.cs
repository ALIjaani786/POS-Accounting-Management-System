namespace PosAccounting.Domain.Enums;

public enum AuditAction
{
    Create = 1,
    Update = 2,
    Delete = 3,
    Login = 4,
    Logout = 5,
    LoginFailed = 6,
    Post = 7,
    Reverse = 8,
    Approve = 9
}
