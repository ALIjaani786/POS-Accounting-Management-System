# Database backup and recovery

All business and accounting data lives in the `PosAccountingDb` SQL Server database. Back it up every day.

## Recommended setup

1. **Recovery model: FULL**, so you can restore to any point in time:

   ```sql
   ALTER DATABASE PosAccountingDb SET RECOVERY FULL;
   ```

2. **Schedule:**
   * a full backup every night
   * a transaction log backup every 15 to 60 minutes during trading hours
3. Copy backup files to a second location (another disk, a NAS or cloud storage) each day. A backup on the same disk as the database does not protect against disk failure.

## Manual backup

In SSMS: right-click **PosAccountingDb** → **Tasks** → **Back Up...**, choose **Full**, and pick a destination file.

Or with T-SQL:

```sql
BACKUP DATABASE PosAccountingDb
TO DISK = N'D:\Backups\PosAccountingDb_FULL.bak'
WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;

BACKUP LOG PosAccountingDb
TO DISK = N'D:\Backups\PosAccountingDb_LOG.trn'
WITH COMPRESSION, CHECKSUM;
```

`COMPRESSION` is not available on SQL Server Express. Remove it there.

## Automating backups

* **SQL Server Standard or Enterprise:** create a Maintenance Plan in SSMS (Management → Maintenance Plans) or SQL Agent jobs with the commands above.
* **SQL Server Express** has no SQL Agent. Save the script below as `backup.sql` and schedule it with Windows Task Scheduler:

  ```sql
  DECLARE @file NVARCHAR(400) = N'D:\Backups\PosAccountingDb_' + FORMAT(GETDATE(), 'yyyyMMdd_HHmm') + N'.bak';
  BACKUP DATABASE PosAccountingDb TO DISK = @file WITH INIT, CHECKSUM;
  ```

  Task action: `sqlcmd -S localhost\SQLEXPRESS -E -i "C:\PosBackup\backup.sql"`

  Delete files older than, say, 30 days with a second scheduled task.

## Verify your backups

A backup you have never restored is not proven. At least once a month:

```sql
RESTORE VERIFYONLY FROM DISK = N'D:\Backups\PosAccountingDb_FULL.bak' WITH CHECKSUM;
```

Then restore it under another name on a test machine and open the app against it.

## Restoring

1. Stop the web application, so nobody writes to the database.
2. Restore the last full backup, then each log backup in order:

   ```sql
   USE master;
   ALTER DATABASE PosAccountingDb SET SINGLE_USER WITH ROLLBACK IMMEDIATE;

   RESTORE DATABASE PosAccountingDb FROM DISK = N'D:\Backups\PosAccountingDb_FULL.bak' WITH NORECOVERY, REPLACE;
   RESTORE LOG PosAccountingDb FROM DISK = N'D:\Backups\PosAccountingDb_LOG.trn' WITH NORECOVERY;
   -- To stop at a moment before a mistake, add: STOPAT = '2026-12-10 14:30:00'
   RESTORE DATABASE PosAccountingDb WITH RECOVERY;

   ALTER DATABASE PosAccountingDb SET MULTI_USER;
   ```

3. Start the application. On start-up it applies any newer migrations automatically.
4. Sign in and check that the Trial Balance balances and the latest invoices are present.

## Moving to a new server

Back up on the old server, restore on the new one, update `ConnectionStrings:DefaultConnection` in `appsettings.json`, and start the app.
