namespace PosAccounting.Application.Dashboard;

public record RecentJournal(int Id, string EntryNumber, DateOnly Date, string Description, string Source, decimal Amount);
