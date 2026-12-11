using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Attendance : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    public TimeOnly? CheckIn { get; set; }
    public TimeOnly? CheckOut { get; set; }
    public decimal OvertimeHours { get; set; }
    public string? Notes { get; set; }
}
