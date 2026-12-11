using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record ReturnResult(int ReturnId, string ReturnNumber, decimal Total, decimal Refunded, decimal Credited);
