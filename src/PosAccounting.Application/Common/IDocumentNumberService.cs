namespace PosAccounting.Application.Common;

/// <summary>Allocates sequential document numbers (INV-000001, JV-000001 ...) safely under concurrency.</summary>
public interface IDocumentNumberService
{
    Task<string> NextAsync(string key, CancellationToken ct = default);
}
