using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PosAccounting.Application.Common;
using PosAccounting.Domain.Common;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Allocates the next number with a single atomic UPDATE ... OUTPUT, so two cashiers can never get
/// the same invoice number. When called inside a transaction, a rollback also returns the number.
/// </summary>
public class DocumentNumberService : IDocumentNumberService
{
    private readonly AppDbContext _db;
    public DocumentNumberService(AppDbContext db) => _db = db;

    public async Task<string> NextAsync(string key, CancellationToken ct = default)
    {
        var conn = _db.Database.GetDbConnection();
        var opened = false;
        if (conn.State != ConnectionState.Open)
        {
            await _db.Database.OpenConnectionAsync(ct);
            opened = true;
        }
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = @"UPDATE DocumentSequences WITH (ROWLOCK)
                                SET NextNumber = NextNumber + 1
                                OUTPUT deleted.Prefix, deleted.NextNumber, deleted.Padding
                                WHERE [Key] = @key";
            var p = cmd.CreateParameter();
            p.ParameterName = "@key";
            p.Value = key;
            cmd.Parameters.Add(p);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new BusinessRuleException($"No document sequence is configured for '{key}'.");
            var prefix = reader.GetString(0);
            var number = reader.GetInt64(1);
            var padding = reader.GetInt32(2);
            return $"{prefix}-{number.ToString().PadLeft(padding, '0')}";
        }
        finally
        {
            if (opened) await _db.Database.CloseConnectionAsync();
        }
    }
}
