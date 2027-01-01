namespace Server.Controllers;
using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class EventsController: ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<EventsController> _logger;

    public EventsController(
        AppDbContext context, 
        ILogger<EventsController> logger
    )
    {
        _context = context;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<EventResponse>> CreateEvent(CreateEventRequest request)
    {
        if (request.Date < DateTime.UtcNow)
        {
            return BadRequest(
                "Event date cannot be in the past."
            );
        }

        var existsVenue = await _context.Venues.FindAsync(request.VenueId);
        if (existsVenue == null){
            return NotFound(
                $"Venue with ID {request.VenueId} not found."
            );
        }

        var newEvent = new Event
        {
            Name = request.Name,
            Description = request.Description,
            Date = request.Date,
            ParticipantCount = request.ParticipantCount,
            RegistrationCount = 0,
            VenueId = request.VenueId
        };

        _context.Events.Add(newEvent);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "EventCreated event {Name} with ID {EventId}, VenueId {VenueId} at {Time}.",
            newEvent.Name, 
            newEvent.Id, 
            newEvent.VenueId,
            DateTime.UtcNow
        );

        return CreatedAtAction(
            nameof(GetEventById), 
            new { id = newEvent.Id }, 
            new EventResponse{
                Id = newEvent.Id,
                Name = newEvent.Name,
                Description = newEvent.Description,
                Date = newEvent.Date,
                VenueId = newEvent.VenueId
            }
        );
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<EventResponse>> GetEventById(int id)
    {
        var eventEntity = await _context.Events.FindAsync(id);
        if (eventEntity == null)
        {
            return NotFound(
                new {
                    message = "Event not found"
                }
            );
        }

        return Ok(
            new EventResponse{
                Id = eventEntity.Id,
                Name = eventEntity.Name,
                Description = eventEntity.Description,
                ParticipantCount = eventEntity.ParticipantCount,
                Date = eventEntity.Date,
                VenueId = eventEntity.VenueId
            }
        );
    }
}