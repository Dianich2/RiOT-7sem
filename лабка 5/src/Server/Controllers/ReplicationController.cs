using Microsoft.AspNetCore.Mvc;
using Server.Services;
using Microsoft.EntityFrameworkCore;
using Server.Contracts;
using Server.Models;

namespace Server.Controllers;

[ApiController]
[Route("api/replication")]
public class ReplicationController : ControllerBase
{
    private readonly DatabaseManager _databaseManager;
    private readonly ReplicationService _replicationService;
    private readonly ILogger<ReplicationController> _logger;

    public ReplicationController(
        DatabaseManager databaseManager,
        ReplicationService replicationService,
        ILogger<ReplicationController> logger)
    {
        _databaseManager = databaseManager;
        _replicationService = replicationService;
        _logger = logger;
    }

    private static readonly SemaphoreSlim _operationSync = new(1, 1);

    [HttpPost("register")]
    public async Task<IActionResult> RegisterParticipant(
        [FromBody] RegisterParticipantRequest request)
    {
        await _operationSync.WaitAsync();

        try
        {
            if (!await _databaseManager.CheckAndFailoverAsync())
            {
                return StatusCode(503, new
                {
                    Message = "No available database."
                });
            }

            var activeDatabase = _databaseManager.ActiveDatabase;

            await using var context = _databaseManager.CreateActiveContext();

            await using var transaction =
                await context.Database.BeginTransactionAsync();

            var participant = await context.Participants
                .FindAsync(request.ParticipantId);

            var eventEntity = await context.Events
                .FindAsync(request.EventId);

            if (participant == null || eventEntity == null)
            {
                return NotFound("Participant or Event not found.");
            }

            var alreadyRegistered = await context.Registrations
                .AnyAsync(r => r.EventId == request.EventId &&
                               r.ParticipantId == request.ParticipantId);

            if (alreadyRegistered)
            {
                return Conflict("Participant is already registered.");
            }

            if (eventEntity.RegistrationCount >= eventEntity.ParticipantCount)
            {
                return Conflict("No seats available.");
            }

            if (activeDatabase == "Primary")
            {
                _databaseManager.SetReplicaSynchronized(false);
            }

            eventEntity.RegistrationCount++;

            var registration = new Registration
            {
                EventId = request.EventId,
                ParticipantId = request.ParticipantId
            };

            context.Registrations.Add(registration);

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            if (activeDatabase == "Primary")
            {
                try
                {
                    await _replicationService.ReplicateEventAsync(request.EventId);

                    _databaseManager.SetReplicaSynchronized(true);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Registration {RegistrationId} was saved, but replication failed.",
                        registration.Id
                    );

                    return StatusCode(202, new
                    {
                        Database = activeDatabase,
                        RegistrationId = registration.Id,
                        EventId = request.EventId,
                        RegistrationCount = eventEntity.RegistrationCount,
                        AvailableSeats =
                            eventEntity.ParticipantCount - eventEntity.RegistrationCount,
                        Replication = "FAILED",
                        Message = "Registration saved in Primary, but Replica is not synchronized."
                    });
                }
            }

            return Ok(new
            {
                Database = activeDatabase,
                RegistrationId = registration.Id,
                EventId = request.EventId,
                RegistrationCount = eventEntity.RegistrationCount,
                AvailableSeats =
                    eventEntity.ParticipantCount - eventEntity.RegistrationCount
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Registration operation failed.");

            return StatusCode(503, new
            {
                Message = "Registration or replication failed."
            });
        }
        finally
        {
            _operationSync.Release();
        }
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus()
    {
        var primaryAvailable =
            await _databaseManager.IsPrimaryAvailableAsync();

        var replicaAvailable =
            await _databaseManager.IsReplicaAvailableAsync();

        return Ok(new
        {
            Primary = primaryAvailable ? "AVAILABLE" : "UNAVAILABLE",
            Replica = replicaAvailable ? "AVAILABLE" : "UNAVAILABLE"
        });
    }

    [HttpPost("event/{eventId:int}")]
    public async Task<IActionResult> ReplicateEvent(int eventId)
    {
        await _operationSync.WaitAsync();

        try
        {
            if (_databaseManager.IsUsingReplica)
            {
                return Conflict(new
                {
                    Message = "Forward replication is forbidden during failover."
                });
            }

            if (!await _databaseManager.IsPrimaryAvailableAsync() ||
                !await _databaseManager.IsReplicaAvailableAsync())
            {
                return StatusCode(503, new
                {
                    Message = "Both databases must be available."
                });
            }

            var wasSynchronized = _databaseManager.IsReplicaSynchronized;
            _databaseManager.SetReplicaSynchronized(false);

            await _replicationService.ReplicateEventAsync(eventId);
            _databaseManager.SetReplicaSynchronized(wasSynchronized);

            return Ok(new
            {
                EventId = eventId,
                Replication = "SUCCESS",
                Time = DateTime.UtcNow,
                ReplicaSynchronized = _databaseManager.IsReplicaSynchronized
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Replication failed for Event {EventId}",
                eventId
            );

            return StatusCode(503, new
            {
                EventId = eventId,
                Replication = "FAILED",
                Message = "Replication could not be completed."
            });
        }
        finally
        {
            _operationSync.Release();
        }
    }

    [HttpGet("event/{eventId:int}")]
    public async Task<IActionResult> GetEvent(int eventId)
    {
        var available = await _databaseManager.CheckAndFailoverAsync();

        if (!available)
        {
            return StatusCode(503, new
            {
                Message = "No available database."
            });
        }

        try
        {
            await using var context = _databaseManager.CreateActiveContext();

            var eventEntity = await context.Events
                .AsNoTracking()
                .Where(e => e.Id == eventId)
                .Select(e => new
                {
                    e.Id,
                    e.Name,
                    e.ParticipantCount,
                    e.RegistrationCount,
                    AvailableSeats = e.ParticipantCount - e.RegistrationCount
                })
                .FirstOrDefaultAsync();

            if (eventEntity == null)
            {
                return NotFound($"Event {eventId} not found.");
            }

            return Ok(new
            {
                Database = _databaseManager.ActiveDatabase,
                Event = eventEntity,
                Time = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read Event {EventId}", eventId);

            return StatusCode(503, new
            {
                Message = "Database read failed."
            });
        }
    }

    [HttpPost("recover")]
    public async Task<IActionResult> Recover()
    {
        await _operationSync.WaitAsync();

        try
        {
            if (!_databaseManager.IsUsingReplica)
            {
                return Conflict(new
                {
                    Message = "Recovery is allowed only after failover."
                });
            }
            if (!await _databaseManager.IsPrimaryAvailableAsync())
            {
                return StatusCode(503, new
                {
                    Message = "Primary is still unavailable."
                });
            }

            if (!await _databaseManager.IsReplicaAvailableAsync())
            {
                return StatusCode(503, new
                {
                    Message = "Replica is unavailable."
                });
            }

            _databaseManager.ClearConnectionPools();

            await using var replicaContext =
                _databaseManager.CreateReplicaContext();

            var eventIds = await replicaContext.Events
                .AsNoTracking()
                .Select(e => e.Id)
                .ToListAsync();

            foreach (var eventId in eventIds)
            {
                await _replicationService.ReplicateEventAsync(
                    eventId,
                    fromReplica: true
                );
            }

            _databaseManager.SetReplicaSynchronized(true);
            _databaseManager.SwitchToPrimary();

            return Ok(new
            {
                Recovery = "SUCCESS",
                ActiveDatabase = _databaseManager.ActiveDatabase,
                SynchronizedEvents = eventIds.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Recovery failed.");

            return StatusCode(503, new
            {
                Recovery = "FAILED",
                Message = "Primary synchronization failed."
            });
        }
        finally
        {
            _operationSync.Release();
        }
    }

    [HttpPost("initialize")]
    public async Task<IActionResult> InitializeReplication()
    {
        await _operationSync.WaitAsync();

        try
        {
            if (_databaseManager.IsUsingReplica)
            {
                return Conflict("Cannot initialize during failover.");
            }

            if (!await _databaseManager.IsPrimaryAvailableAsync() ||
                !await _databaseManager.IsReplicaAvailableAsync())
            {
                return StatusCode(503, "Both databases must be available.");
            }

            await using var primaryContext =
                _databaseManager.CreatePrimaryContext();

            var eventIds = await primaryContext.Events
                .AsNoTracking()
                .Select(e => e.Id)
                .ToListAsync();

            foreach (var eventId in eventIds)
            {
                await _replicationService.ReplicateEventAsync(eventId);
            }

            _databaseManager.SetReplicaSynchronized(true);

            return Ok(new
            {
                Replication = "INITIALIZED",
                SynchronizedEvents = eventIds.Count
            });
        }
        catch (Exception ex)
        {
            _databaseManager.SetReplicaSynchronized(false);
            _logger.LogError(ex, "Replication initialization failed.");

            return StatusCode(503, "Replication initialization failed.");
        }
        finally
        {
            _operationSync.Release();
        }
    }
}