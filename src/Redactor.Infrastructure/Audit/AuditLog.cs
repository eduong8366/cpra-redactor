using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Redactor.Application.Audit;
using Redactor.Application.Common;
using Redactor.Domain.Audit;
using Redactor.Infrastructure.Persistence;

namespace Redactor.Infrastructure.Audit;

public sealed class AuditLog(RedactorDbContext db, ICurrentUser currentUser, IAgencyClock clock) : IAuditLog
{
    private static readonly JsonSerializerOptions DetailsJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task AppendAsync(AuditRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        // Join the caller's transaction so the event commits or rolls back with the change it records.
        var ownTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            // Serialize appends so two writers cannot both link to the same previous hash.
            // The lock is released when the transaction ends.
            await db.Database.ExecuteSqlRawAsync(
                """
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = N'audit-chain', @LockMode = N'Exclusive',
                    @LockOwner = N'Transaction', @LockTimeout = 15000;
                IF @result < 0 THROW 51000, 'Could not acquire the audit chain lock.', 1;
                """,
                cancellationToken);

            var prevHash = await db.AuditEvents
                .OrderByDescending(e => e.Id)
                .Select(e => e.Hash)
                .FirstOrDefaultAsync(cancellationToken) ?? AuditHashChain.GenesisHash;

            var content = new AuditEventContent(
                clock.UtcNow,
                record.ActorUserId ?? currentUser.UserId,
                record.ActorRole ?? currentUser.Role,
                record.Action,
                record.EntityType,
                record.EntityId,
                record.RequestId,
                record.DocumentId,
                record.Details is null ? "{}" : JsonSerializer.Serialize(record.Details, DetailsJsonOptions),
                Truncate(currentUser.CorrelationId, AuditEvent.CorrelationIdMaxLength));

            db.AuditEvents.Add(AuditEvent.Create(content, prevHash));
            await db.SaveChangesAsync(cancellationToken);

            if (ownTransaction is not null)
            {
                await ownTransaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (ownTransaction is not null)
            {
                await ownTransaction.DisposeAsync();
            }
        }
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
