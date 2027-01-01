namespace Server.Controllers;

using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.PubSub.Publishers;
using Server.PubSub.Events;
using Npgsql;

[ApiController]
[Route("api/[controller]")]
public class RegistrationsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<RegistrationsController> _logger;
    private readonly int _raceConditionDelayMS;
    private readonly IEventPublisher _publisher;

    private static readonly object _syncObj = new();

    public RegistrationsController(
        AppDbContext context,
        ILogger<RegistrationsController> logger,
        IConfiguration configuration,
        IEventPublisher publisher)
    {
        _context = context;
        _logger = logger;
        _publisher = publisher;

        _raceConditionDelayMS =
            configuration.GetValue<int>(
                "Lab4:RaceConditionDelayMs"
            );

        if (_raceConditionDelayMS == 0)
        {
            _raceConditionDelayMS = 5000;
        }
    }


    [HttpPost]
    public async Task<ActionResult<RegistrationResponse>> RegisterParticipant(RegisterParticipantRequest request)
    {
        var clientName = HttpContext.Request.Headers["X-Client-Name"].ToString();
        if (string.IsNullOrWhiteSpace(clientName))
        {
            clientName = "UnknownClient";
        }

        if (_context.Database.IsNpgsql())
        {
            return await RegisterParticipantPostgresAsync(
                request,
                clientName);
        }

        var startThreadId = Environment.CurrentManagedThreadId;
        var startTime = DateTime.UtcNow;

        _logger.LogInformation(
            "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | START | Thread: {ThreadId}",
            startTime,
            clientName,
            startThreadId
        );

        try
        {
            var existsParticipant = await _context.Participants.FindAsync(request.ParticipantId);
            if (existsParticipant == null)
            {
                return NotFound(
                    $"Participant with ID {request.ParticipantId} not found."
                );
            }

            RegistrationResponse? createdResponse = null;

            lock (_syncObj)
            {
                _logger.LogInformation(
                    "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | LOCK",
                    DateTime.UtcNow,
                    clientName
                );

                try
                {
                    var isRegistrationExists = _context.Registrations.Any(r =>
                    r.EventId == request.EventId
                        && r.ParticipantId == request.ParticipantId
                );

                    if (isRegistrationExists)
                    {
                        return Conflict(
                            $"Participant with ID {request.ParticipantId} is already registered for Event with ID {request.EventId}."
                        );
                    }

                    var existsEvent = _context.Events.Find(request.EventId);
                    if (existsEvent == null)
                    {
                        return NotFound(
                            $"Event with ID {request.EventId} not found."
                        );
                    }

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | CHECK | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                        DateTime.UtcNow,
                        clientName,
                        existsEvent.RegistrationCount,
                        existsEvent.ParticipantCount
                    );

                    if (existsEvent.RegistrationCount + 1 > existsEvent.ParticipantCount)
                    {
                        _logger.LogInformation(
                            "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | FAIL | Reason: No seats available",
                            DateTime.UtcNow,
                            clientName
                        );

                        return Conflict(
                            $"No seats available"
                        );
                    }

                    Thread.Sleep(
                        _raceConditionDelayMS
                    );

                    existsEvent.RegistrationCount++;

                    _logger.LogInformation(
                       "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | UPDATE_COUNT | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                       DateTime.UtcNow,
                       clientName,
                       existsEvent.RegistrationCount,
                       existsEvent.ParticipantCount
                   );

                    var newRegistration = new Registration
                    {
                        EventId = request.EventId,
                        ParticipantId = request.ParticipantId
                    };

                    _context.Registrations.Add(newRegistration);
                    _context.SaveChanges();

                    _logger.LogInformation(
                        "ParticipantRegistered for participant {ParticipantId} for Event {EventId} at {Time}.",
                        newRegistration.ParticipantId,
                        newRegistration.EventId,
                        DateTime.UtcNow
                    );

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | SUCCESS",
                        DateTime.UtcNow,
                        clientName
                    );

                    createdResponse = new RegistrationResponse
                    {
                        Id = newRegistration.Id,
                        EventId = newRegistration.EventId,
                        ParticipantId = newRegistration.ParticipantId,
                        RegisteredAt = newRegistration.RegisteredAt
                    };
                }
                finally
                {
                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | UNLOCK",
                        DateTime.UtcNow,
                        clientName
                    );
                }
            }


            if (createdResponse == null)
            {
                throw new InvalidOperationException(
                    "Registration response was not created."
                );
            }

            var eventMessage = new PubSubEvent
            {
                EventType = EventTypes.ParticipantRegistered,
                EntityId = createdResponse.Id,
                ClientId = clientName,
                Data = new Dictionary<string, string>
                {
                    ["EventId"] = createdResponse.EventId.ToString(),
                    ["ParticipantId"] = createdResponse.ParticipantId.ToString()
                }
            };

            try
            {
                var publicationResult = await _publisher.PublishAsync(eventMessage);

                _logger.LogInformation(
                    "ParticipantRegistered published | EventId: {EventId} | Success: {Success} | Failed: {Failed}",
                    eventMessage.Id,
                    publicationResult.SuccessCount,
                    publicationResult.FailureCount
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to publish ParticipantRegistered | RegistrationId: {RegistrationId}",
                    createdResponse.Id
                );
            }

            return CreatedAtAction(
                nameof(GetRegistrationById),
                new { id = createdResponse.Id },
                createdResponse
            );

        }
        catch (OperationCanceledException)
        {
            var curThreadId = Environment.CurrentManagedThreadId;
            _logger.LogInformation(
               "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | CANCELLED | Thread: {ThreadId}",
               DateTime.UtcNow,
               clientName,
               curThreadId
           );

            return new EmptyResult();
        }
        finally
        {
            var endThreadId = Environment.CurrentManagedThreadId;
            var endTime = DateTime.UtcNow;

            _logger.LogInformation(
                "[{Time}] Client: {ClientName} | Operation: RegisterParticipant | END | Thread: {ThreadId} | Duration: {Duration}",
                endTime,
                clientName,
                endThreadId,
                endTime - startTime
            );
        }
    }


    private async Task<ActionResult<RegistrationResponse>>
        RegisterParticipantPostgresAsync(
            RegisterParticipantRequest request,
            string clientName)
    {
        var cancellationToken = HttpContext.RequestAborted;

        RegistrationResponse response;

        try
        {
            await using (var transaction =
                await _context.Database.BeginTransactionAsync(
                    cancellationToken))
            {
                var events = await _context.Events
                    .FromSqlInterpolated(
                        $"""SELECT * FROM "Events" WHERE "Id" = {request.EventId} FOR UPDATE""")
                    .ToListAsync(cancellationToken);

                var eventEntity = events.SingleOrDefault();

                if (eventEntity == null)
                {
                    return NotFound(
                        $"Event with ID {request.EventId} not found.");
                }

                var participantExists = await _context.Participants
                    .AnyAsync(
                        p => p.Id == request.ParticipantId,
                        cancellationToken);

                if (!participantExists)
                {
                    return NotFound(
                        $"Participant with ID {request.ParticipantId} not found.");
                }

                var alreadyRegistered = await _context.Registrations
                    .AnyAsync(
                        r => r.EventId == request.EventId &&
                             r.ParticipantId == request.ParticipantId,
                        cancellationToken);

                if (alreadyRegistered)
                {
                    return Conflict(
                        "Participant is already registered for this event.");
                }

                if (eventEntity.RegistrationCount >=
                    eventEntity.ParticipantCount)
                {
                    return Conflict("No seats available.");
                }

                eventEntity.RegistrationCount++;

                var registration = new Registration
                {
                    EventId = request.EventId,
                    ParticipantId = request.ParticipantId
                };

                _context.Registrations.Add(registration);

                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                response = new RegistrationResponse
                {
                    Id = registration.Id,
                    EventId = registration.EventId,
                    ParticipantId = registration.ParticipantId,
                    RegisteredAt = registration.RegisteredAt
                };
            }
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            _logger.LogWarning(
                ex,
                "Duplicate registration for Event {EventId}, Participant {ParticipantId}",
                request.EventId,
                request.ParticipantId);

            return Conflict("Registration conflicts with a unique constraint.");
        }

        // Публикуем событие только после успешного COMMIT.
        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = response.Id,
            ClientId = clientName,
            Data = new Dictionary<string, string>
            {
                ["EventId"] = response.EventId.ToString(),
                ["ParticipantId"] = response.ParticipantId.ToString()
            }
        };

        try
        {
            var result = await _publisher.PublishAsync(eventMessage);

            _logger.LogInformation(
                "ParticipantRegistered published | EventId: {EventId} | Success: {Success} | Failed: {Failed}",
                eventMessage.Id,
                result.SuccessCount,
                result.FailureCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish ParticipantRegistered | RegistrationId: {RegistrationId}",
                response.Id);
        }

        return CreatedAtAction(
            nameof(GetRegistrationById),
            new { id = response.Id },
            response);
    }


    [HttpGet("{id}")]
    public async Task<ActionResult<RegistrationResponse>> GetRegistrationById(int id)
    {
        var registrationEntity = await _context.Registrations.FindAsync(id);
        if (registrationEntity == null)
        {
            return NotFound(
                new
                {
                    message = "Registration not found"
                }
            );
        }

        return Ok(
            new RegistrationResponse
            {
                Id = registrationEntity.Id,
                EventId = registrationEntity.EventId,
                ParticipantId = registrationEntity.ParticipantId,
                RegisteredAt = registrationEntity.RegisteredAt
            }
        );
    }

    [HttpDelete("{id}")]
    public async Task<ActionResult> CancelRegistration(int id)
    {
        var registrationEntity = await _context.Registrations.FindAsync(id);
        if (registrationEntity == null)
        {
            return NotFound(
                new
                {
                    message = "Registration not found"
                }
            );
        }


        var ticketEntity = await _context.Tickets
            .FirstOrDefaultAsync(t => t.RegistrationId == id);

        if (ticketEntity != null)
        {
            _context.Tickets.Remove(ticketEntity);
        }


        var eventEntity = await _context.Events.FindAsync(registrationEntity.EventId);
        if (eventEntity != null)
        {
            eventEntity.RegistrationCount--;
        }

        _context.Registrations.Remove(registrationEntity);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "RegistrationCancelled with ID {Id} at {Time}.",
            registrationEntity.Id,
            DateTime.UtcNow
        );

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.RegistrationCancelled,
            EntityId = registrationEntity.Id,
            ClientId = HttpContext.Request.Headers["X-Client-Name"].ToString(),
            Data = new Dictionary<string, string>
            {
                ["EventId"] = registrationEntity.EventId.ToString(),
                ["ParticipantId"] = registrationEntity.ParticipantId.ToString()
            }
        };

        try
        {
            var publicationResult = await _publisher.PublishAsync(eventMessage);

            _logger.LogInformation(
                "RegistrationCancelled published | EventId: {EventId} | Success: {Success} | Failed: {Failed}",
                eventMessage.Id,
                publicationResult.SuccessCount,
                publicationResult.FailureCount
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish RegistrationCancelled | RegistrationId: {RegistrationId}",
                registrationEntity.Id
            );
        }

        return NoContent();
    }

    [HttpPost("withoutT")]
    public async Task<ActionResult<RegistrationResponse>> RegisterParticipantWithoutTransaction(RegisterParticipantRequestNewForTest request)
    {
        var clientName = HttpContext.Request.Headers["X-Client-Name"].ToString();
        if (string.IsNullOrWhiteSpace(clientName))
        {
            clientName = "UnknownClient";
        }

        var startThreadId = Environment.CurrentManagedThreadId;
        var startTime = DateTime.UtcNow;

        _logger.LogInformation(
            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | START | Thread: {ThreadId}",
            startTime,
            clientName,
            startThreadId
        );

        try
        {
            var existsParticipant = await _context.Participants.FindAsync(request.ParticipantId);
            if (existsParticipant == null)
            {
                return NotFound(
                    $"Participant with ID {request.ParticipantId} not found."
                );
            }

            lock (_syncObj)
            {
                _logger.LogInformation(
                    "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | LOCK",
                    DateTime.UtcNow,
                    clientName
                );

                try
                {
                    var isRegistrationExists = _context.Registrations.Any(r =>
                    r.EventId == request.EventId
                        && r.ParticipantId == request.ParticipantId
                );

                    if (isRegistrationExists)
                    {
                        return Conflict(
                            $"Participant with ID {request.ParticipantId} is already registered for Event with ID {request.EventId}."
                        );
                    }

                    var existsEvent = _context.Events.Find(request.EventId);
                    if (existsEvent == null)
                    {
                        return NotFound(
                            $"Event with ID {request.EventId} not found."
                        );
                    }

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | CHECK | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                        DateTime.UtcNow,
                        clientName,
                        existsEvent.RegistrationCount,
                        existsEvent.ParticipantCount
                    );

                    if (existsEvent.RegistrationCount + 1 > existsEvent.ParticipantCount)
                    {
                        _logger.LogInformation(
                            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | FAIL | Reason: No seats available",
                            DateTime.UtcNow,
                            clientName
                        );

                        return Conflict(
                            $"No seats available"
                        );
                    }

                    Thread.Sleep(
                        _raceConditionDelayMS
                    );

                    existsEvent.RegistrationCount++;

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | OPERATION_1 - INCREASE_REGISTRATION_COUNT | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                        DateTime.UtcNow,
                        clientName,
                        existsEvent.RegistrationCount,
                        existsEvent.ParticipantCount
                    );

                    _logger.LogInformation(
                       "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | UPDATE_COUNT | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                       DateTime.UtcNow,
                       clientName,
                       existsEvent.RegistrationCount,
                       existsEvent.ParticipantCount
                   );

                    _context.SaveChanges();

                    if (request.SimulateError)
                    {
                        _logger.LogInformation(
                            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | SIMULATE_ERROR ",
                            DateTime.UtcNow,
                            clientName
                        );

                        throw new InvalidOperationException("Simulate Error");
                    }

                    var newRegistration = new Registration
                    {
                        EventId = request.EventId,
                        ParticipantId = request.ParticipantId
                    };

                    _context.Registrations.Add(newRegistration);
                    _context.SaveChanges();

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | OPERATION_2 - CREATE_REGISTRATION",
                        DateTime.UtcNow,
                        clientName
                    );

                    _logger.LogInformation(
                        "ParticipantRegistered for participant {ParticipantId} for Event {EventId} at {Time}.",
                        newRegistration.ParticipantId,
                        newRegistration.EventId,
                        DateTime.UtcNow
                    );

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | SUCCESS",
                        DateTime.UtcNow,
                        clientName
                    );

                    return CreatedAtAction(
                        nameof(GetRegistrationById),
                        new { id = newRegistration.Id },
                        new RegistrationResponse
                        {
                            Id = newRegistration.Id,
                            EventId = newRegistration.EventId,
                            ParticipantId = newRegistration.ParticipantId,
                            RegisteredAt = newRegistration.RegisteredAt
                        }
                    );
                }
                finally
                {
                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | UNLOCK",
                        DateTime.UtcNow,
                        clientName
                    );
                }
            }
        }
        catch (OperationCanceledException)
        {
            var curThreadId = Environment.CurrentManagedThreadId;
            _logger.LogInformation(
               "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | CANCELLED | Thread: {ThreadId}",
               DateTime.UtcNow,
               clientName,
               curThreadId
           );

            return new EmptyResult();
        }
        catch (InvalidOperationException)
        {
            var curThreadId = Environment.CurrentManagedThreadId;
            _logger.LogInformation(
               "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | CATCH_SIMULATED_ERROR | Thread: {ThreadId}",
               DateTime.UtcNow,
               clientName,
               curThreadId
           );

            return StatusCode(
                StatusCodes.Status500InternalServerError,
                "Simulated error"
            );
        }
        finally
        {
            var endThreadId = Environment.CurrentManagedThreadId;
            var endTime = DateTime.UtcNow;

            _logger.LogInformation(
                "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithoutTransaction | END | Thread: {ThreadId} | Duration: {Duration}",
                endTime,
                clientName,
                endThreadId,
                endTime - startTime
            );
        }
    }

    [HttpPost("withT")]
    public async Task<ActionResult<RegistrationResponse>> RegisterParticipantWithTransaction(RegisterParticipantRequestNewForTest request)
    {
        var clientName = HttpContext.Request.Headers["X-Client-Name"].ToString();
        if (string.IsNullOrWhiteSpace(clientName))
        {
            clientName = "UnknownClient";
        }

        var startThreadId = Environment.CurrentManagedThreadId;
        var startTime = DateTime.UtcNow;

        _logger.LogInformation(
            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | START | Thread: {ThreadId}",
            startTime,
            clientName,
            startThreadId
        );

        try
        {
            var existsParticipant = await _context.Participants.FindAsync(request.ParticipantId);
            if (existsParticipant == null)
            {
                return NotFound(
                    $"Participant with ID {request.ParticipantId} not found."
                );
            }

            lock (_syncObj)
            {
                _logger.LogInformation(
                    "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | LOCK",
                    DateTime.UtcNow,
                    clientName
                );

                using var transaction = _context.Database.BeginTransaction();

                _logger.LogInformation(
                    "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | BEGIN_TRANSACTION",
                    DateTime.UtcNow,
                    clientName
                );

                try
                {
                    var isRegistrationExists = _context.Registrations.Any(r =>
                    r.EventId == request.EventId
                        && r.ParticipantId == request.ParticipantId
                );

                    if (isRegistrationExists)
                    {
                        return Conflict(
                            $"Participant with ID {request.ParticipantId} is already registered for Event with ID {request.EventId}."
                        );
                    }

                    var existsEvent = _context.Events.Find(request.EventId);
                    if (existsEvent == null)
                    {
                        return NotFound(
                            $"Event with ID {request.EventId} not found."
                        );
                    }

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | CHECK | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                        DateTime.UtcNow,
                        clientName,
                        existsEvent.RegistrationCount,
                        existsEvent.ParticipantCount
                    );

                    if (existsEvent.RegistrationCount + 1 > existsEvent.ParticipantCount)
                    {
                        _logger.LogInformation(
                            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | FAIL | Reason: No seats available",
                            DateTime.UtcNow,
                            clientName
                        );

                        return Conflict(
                            $"No seats available"
                        );
                    }

                    Thread.Sleep(
                        _raceConditionDelayMS
                    );

                    existsEvent.RegistrationCount++;

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | OPERATION_1 - INCREASE_REGISTRATION_COUNT | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                        DateTime.UtcNow,
                        clientName,
                        existsEvent.RegistrationCount,
                        existsEvent.ParticipantCount
                    );

                    _logger.LogInformation(
                       "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | UPDATE_COUNT | RegistrationCount: {RegistrationCount} | ParticipantCount: {ParticipantCount}",
                       DateTime.UtcNow,
                       clientName,
                       existsEvent.RegistrationCount,
                       existsEvent.ParticipantCount
                   );

                    _context.SaveChanges();

                    if (request.SimulateError)
                    {
                        _logger.LogInformation(
                            "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | SIMULATE_ERROR ",
                            DateTime.UtcNow,
                            clientName
                        );

                        throw new InvalidOperationException("Simulate Error");
                    }

                    var newRegistration = new Registration
                    {
                        EventId = request.EventId,
                        ParticipantId = request.ParticipantId
                    };

                    _context.Registrations.Add(newRegistration);
                    _context.SaveChanges();

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | OPERATION_2 - CREATE_REGISTRATION",
                        DateTime.UtcNow,
                        clientName
                    );

                    _logger.LogInformation(
                        "ParticipantRegistered for participant {ParticipantId} for Event {EventId} at {Time}.",
                        newRegistration.ParticipantId,
                        newRegistration.EventId,
                        DateTime.UtcNow
                    );

                    transaction.Commit();

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | COMMIT_TRANSACTION",
                        DateTime.UtcNow,
                        clientName
                    );

                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | SUCCESS",
                        DateTime.UtcNow,
                        clientName
                    );

                    return CreatedAtAction(
                        nameof(GetRegistrationById),
                        new { id = newRegistration.Id },
                        new RegistrationResponse
                        {
                            Id = newRegistration.Id,
                            EventId = newRegistration.EventId,
                            ParticipantId = newRegistration.ParticipantId,
                            RegisteredAt = newRegistration.RegisteredAt
                        }
                    );
                }
                catch
                {
                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | ROLLBACK ",
                        DateTime.UtcNow,
                        clientName
                    );

                    transaction.Rollback();
                    throw;
                }
                finally
                {
                    _logger.LogInformation(
                        "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | UNLOCK",
                        DateTime.UtcNow,
                        clientName
                    );
                }
            }
        }
        catch (OperationCanceledException)
        {
            var curThreadId = Environment.CurrentManagedThreadId;
            _logger.LogInformation(
               "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | CANCELLED | Thread: {ThreadId}",
               DateTime.UtcNow,
               clientName,
               curThreadId
           );

            return new EmptyResult();
        }
        catch (InvalidOperationException)
        {
            var curThreadId = Environment.CurrentManagedThreadId;
            _logger.LogInformation(
               "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | CATCH_SIMULATED_ERROR | Thread: {ThreadId}",
               DateTime.UtcNow,
               clientName,
               curThreadId
           );

            return StatusCode(
                StatusCodes.Status500InternalServerError,
                "Simulated error"
            );
        }
        finally
        {
            var endThreadId = Environment.CurrentManagedThreadId;
            var endTime = DateTime.UtcNow;

            _logger.LogInformation(
                "[{Time}] Client: {ClientName} | Operation: RegisterParticipantWithTransaction | END | Thread: {ThreadId} | Duration: {Duration}",
                endTime,
                clientName,
                endThreadId,
                endTime - startTime
            );
        }
    }
}