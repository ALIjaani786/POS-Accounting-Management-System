namespace PosAccounting.Domain.Common;

/// <summary>Raised when an operation would break a business or accounting rule. Safe to show to users.</summary>
public class BusinessRuleException : Exception
{
    public BusinessRuleException(string message) : base(message) { }
}
