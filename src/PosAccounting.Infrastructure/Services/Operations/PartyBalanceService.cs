using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Operations;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

public class PartyBalanceService : IPartyBalanceService
{
    private readonly AppDbContext _db;
    public PartyBalanceService(AppDbContext db) => _db = db;

    private IQueryable<Domain.Entities.JournalEntryLine> Posted(string key)
        => _db.JournalEntryLines.Where(l => l.Account!.SystemKey == key
            && (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed));

    public async Task<decimal> CustomerBalanceAsync(int customerId, CancellationToken ct = default)
        => await Posted(SystemAccounts.AccountsReceivable).Where(l => l.CustomerId == customerId)
            .SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0;

    public async Task<Dictionary<int, decimal>> CustomerBalancesAsync(CancellationToken ct = default)
        => await Posted(SystemAccounts.AccountsReceivable).Where(l => l.CustomerId != null)
            .GroupBy(l => l.CustomerId!.Value)
            .Select(g => new { g.Key, Bal = g.Sum(l => l.Debit - l.Credit) })
            .ToDictionaryAsync(x => x.Key, x => x.Bal, ct);

    public async Task<decimal> SupplierBalanceAsync(int supplierId, CancellationToken ct = default)
        => await Posted(SystemAccounts.AccountsPayable).Where(l => l.SupplierId == supplierId)
            .SumAsync(l => (decimal?)(l.Credit - l.Debit), ct) ?? 0;

    public async Task<Dictionary<int, decimal>> SupplierBalancesAsync(CancellationToken ct = default)
        => await Posted(SystemAccounts.AccountsPayable).Where(l => l.SupplierId != null)
            .GroupBy(l => l.SupplierId!.Value)
            .Select(g => new { g.Key, Bal = g.Sum(l => l.Credit - l.Debit) })
            .ToDictionaryAsync(x => x.Key, x => x.Bal, ct);

    public Task<IReadOnlyList<PartyLedgerLine>> CustomerStatementAsync(int customerId, CancellationToken ct = default)
        => StatementAsync(Posted(SystemAccounts.AccountsReceivable).Where(l => l.CustomerId == customerId), debitNormal: true, ct);

    public Task<IReadOnlyList<PartyLedgerLine>> SupplierStatementAsync(int supplierId, CancellationToken ct = default)
        => StatementAsync(Posted(SystemAccounts.AccountsPayable).Where(l => l.SupplierId == supplierId), debitNormal: false, ct);

    private static async Task<IReadOnlyList<PartyLedgerLine>> StatementAsync(IQueryable<Domain.Entities.JournalEntryLine> q, bool debitNormal, CancellationToken ct)
    {
        var rows = await q.OrderBy(l => l.JournalEntry!.EntryDate).ThenBy(l => l.JournalEntryId).ThenBy(l => l.Id)
            .Select(l => new { l.JournalEntry!.EntryDate, l.JournalEntry.EntryNumber, l.JournalEntryId, l.JournalEntry.Description, l.JournalEntry.Reference, l.Debit, l.Credit })
            .ToListAsync(ct);
        decimal running = 0;
        return rows.Select(r =>
        {
            running += debitNormal ? r.Debit - r.Credit : r.Credit - r.Debit;
            return new PartyLedgerLine(r.EntryDate, r.EntryNumber, r.JournalEntryId, r.Description, r.Reference, r.Debit, r.Credit, running);
        }).ToList();
    }
}
