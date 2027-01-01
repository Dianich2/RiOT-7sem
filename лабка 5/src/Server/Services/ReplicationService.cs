using Microsoft.EntityFrameworkCore;
using Server.Models;

namespace Server.Services;

public class ReplicationService
{
    private readonly DatabaseManager _databaseManager;
    private readonly ILogger<ReplicationService> _logger;
    private static readonly SemaphoreSlim _sync = new(1, 1);

    public ReplicationService(ILogger<ReplicationService> logger, DatabaseManager databaseManager)
    {
        _databaseManager = databaseManager;
        _logger = logger;
    }

    public async Task ReplicateEventAsync(int eventId, bool fromReplica = false)
    {
        await _sync.WaitAsync();
        try
        {
            await using var pContext = fromReplica ? _databaseManager.CreateReplicaContext() : _databaseManager.CreatePrimaryContext();

            await using var rContext = fromReplica ? _databaseManager.CreatePrimaryContext() : _databaseManager.CreateReplicaContext();

            var searchEvent = await pContext.Events.FirstOrDefaultAsync(e => e.Id == eventId);
            if (searchEvent == null)
            {
                throw new InvalidOperationException(
                    $"Event {eventId} not found in source database."
                );
            }

            await using var rTrasaction = await rContext.Database.BeginTransactionAsync();
            var searchEventInReplica = await rContext.Events.FirstOrDefaultAsync(e => e.Id == eventId);
            if (searchEventInReplica == null)
            {
                throw new InvalidOperationException(
                    $"Event {eventId} not found in target database."
                );
            }
            else
            {
                searchEventInReplica.Name = searchEvent.Name;
                searchEventInReplica.Date = searchEvent.Date;
                searchEventInReplica.Description = searchEvent.Description;
                searchEventInReplica.ParticipantCount = searchEvent.ParticipantCount;
                searchEventInReplica.RegistrationCount = searchEvent.RegistrationCount;
                searchEventInReplica.VenueId = searchEvent.VenueId;
            }

            var primaryRegistrations = await pContext.Registrations
                .AsNoTracking()
                .Where(r => r.EventId == eventId)
                .ToListAsync();

            var replicaRegistrations = await rContext.Registrations
                .Where(r => r.EventId == eventId)
                .ToListAsync();

            foreach (var reg in primaryRegistrations)
            {
                var replicaReg = replicaRegistrations.FirstOrDefault(r => r.Id == reg.Id);
                if (replicaReg == null)
                {
                    var registrationCopy = new Registration
                    {
                        Id = reg.Id,
                        EventId = reg.EventId,
                        ParticipantId = reg.ParticipantId,
                        RegisteredAt = reg.RegisteredAt
                    };

                    rContext.Registrations.Add(registrationCopy);
                }
                else
                {
                    replicaReg.EventId = reg.EventId;
                    replicaReg.ParticipantId = reg.ParticipantId;
                    replicaReg.RegisteredAt = reg.RegisteredAt;
                }
            }

            foreach (var reg in replicaRegistrations)
            {
                if (!primaryRegistrations.Any(r => r.Id == reg.Id))
                {
                    rContext.Registrations.Remove(reg);
                }
            }

            await rContext.SaveChangesAsync();

            if (rContext.Database.IsNpgsql())
            {
                await rContext.Database.ExecuteSqlRawAsync("""
        SELECT setval(
            pg_get_serial_sequence('"Registrations"', 'Id'),
            GREATEST(
                (SELECT last_value FROM "Registrations_Id_seq"),
                COALESCE((SELECT MAX("Id") FROM "Registrations"), 0),
                1
            ),
            true
        );
        """);
            }
            await rTrasaction.CommitAsync();

            _logger.LogInformation(
                "[{Time}] Replication | EventId: {EventId} | Direction: {Direction} | SUCCESS",
                DateTime.UtcNow,
                eventId,
                fromReplica ? "Replica -> Primary" : "Primary -> Replica"
            );
        }
        finally
        {
            _sync.Release();
        }
    }
}