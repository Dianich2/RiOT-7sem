namespace Server.Controllers;
using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;


[ApiController]
[Route("api/[controller]")]
public class RegistrationsController: ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<RegistrationsController> _logger;

    public RegistrationsController(
        AppDbContext context, 
        ILogger<RegistrationsController> logger
    )
    {
        _context = context;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<RegistrationResponse>> RegisterParticipant(RegisterParticipantRequest request)
    {
        var existsEvent = await _context.Events.FindAsync(request.EventId);
        if (existsEvent == null){
            return NotFound(
                $"Event with ID {request.EventId} not found."
            );
        }

        if (existsEvent.RegistrationCount + 1 > existsEvent.ParticipantCount)
        {
            return Conflict(
                $"No seats available"
            );
        }

        existsEvent.RegistrationCount++;

        var existsParticipant = await _context.Participants.FindAsync(request.ParticipantId);
        if (existsParticipant == null){
            return NotFound(
                $"Participant with ID {request.ParticipantId} not found."
            );
        }

        var isRegistrationExists = await _context.Registrations.AnyAsync(r => 
            r.EventId == request.EventId 
                && r.ParticipantId == request.ParticipantId
        );

        if (isRegistrationExists)
        {
            return Conflict(
                $"Participant with ID {request.ParticipantId} is already registered for Event with ID {request.EventId}."
            );
        }

        var newRegistration = new Registration
        {
            EventId = request.EventId,
            ParticipantId = request.ParticipantId
        };

        _context.Registrations.Add(newRegistration);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "ParticipantRegistered for participant {ParticipantId} for Event {EventId} at {Time}.",
            newRegistration.ParticipantId,
            newRegistration.EventId,
            DateTime.UtcNow
        );

        return CreatedAtAction(
            nameof(GetRegistrationById),
            new { id = newRegistration.Id },
            new RegistrationResponse{
                Id = newRegistration.Id,
                EventId = newRegistration.EventId,
                ParticipantId = newRegistration.ParticipantId,
                RegisteredAt = newRegistration.RegisteredAt
            }
        );
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<RegistrationResponse>> GetRegistrationById(int id)
    {
        var registrationEntity = await _context.Registrations.FindAsync(id);
        if (registrationEntity == null)
        {
            return NotFound(
                new {
                    message = "Registration not found"
                }
            );
        }

        return Ok(            
            new RegistrationResponse{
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
                new {
                    message = "Registration not found"
                }
            );
        }

        var ticketEntity = await _context.Tickets.FindAsync(id);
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

        return NoContent();
    }
}