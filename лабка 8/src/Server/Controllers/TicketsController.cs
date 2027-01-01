namespace Server.Controllers;

using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Server.PubSub.Publishers;
using Server.PubSub.Events;

[ApiController]
[Route("api/[controller]")]
public class TicketsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<TicketsController> _logger;
    private readonly IEventPublisher _publisher;

    public TicketsController(
        AppDbContext context,
        ILogger<TicketsController> logger,
        IEventPublisher publisher
    )
    {
        _context = context;
        _logger = logger;
        _publisher = publisher;
    }

    [HttpPost]
    public async Task<ActionResult<TicketResponse>> IssueTicket(IssueTicketRequest request)
    {
        var existsRegistration = await _context.Registrations.FindAsync(request.RegistrationId);
        if (existsRegistration == null)
        {
            return NotFound(
                $"Registration with ID {request.RegistrationId} not found."
            );
        }

        var isTicketExists = await _context.Tickets.AnyAsync(
            t => t.RegistrationId == request.RegistrationId);

        if (isTicketExists)
        {
            return Conflict(
                $"Ticket for Registration with ID {request.RegistrationId} already exists."
            );
        }

        var newTicket = new Ticket
        {
            RegistrationId = request.RegistrationId,
            IssuedAt = DateTime.UtcNow,
            Number = Guid.NewGuid().ToString()
        };

        _context.Tickets.Add(newTicket);
        await _context.SaveChangesAsync();


        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.TicketIssued,
            EntityId = newTicket.Id,
            ClientId = HttpContext.Request.Headers["X-Client-Name"].ToString(),
            Data = new Dictionary<string, string>
            {
                ["RegistrationId"] = newTicket.RegistrationId.ToString(),
                ["TicketNumber"] = newTicket.Number
            }
        };

        try
        {
            var publicationResult = await _publisher.PublishAsync(eventMessage);

            _logger.LogInformation(
                "TicketIssued published | EventId: {EventId} | Success: {Success} | Failed: {Failed}",
                eventMessage.Id,
                publicationResult.SuccessCount,
                publicationResult.FailureCount
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish TicketIssued | TicketId: {TicketId}",
                newTicket.Id
            );
        }


        return CreatedAtAction(
            nameof(GetTicketById),
            new { id = newTicket.Id },
            new TicketResponse
            {
                Id = newTicket.Id,
                RegistrationId = newTicket.RegistrationId,
                Number = newTicket.Number,
                IssuedAt = newTicket.IssuedAt
            }
        );
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<TicketResponse>> GetTicketById(int id)
    {
        var ticketEntity = await _context.Tickets.FindAsync(id);
        if (ticketEntity == null)
        {
            return NotFound(
                new
                {
                    message = "Ticket not found"
                }
            );
        }

        return Ok(
            new TicketResponse
            {
                Id = ticketEntity.Id,
                RegistrationId = ticketEntity.RegistrationId,
                Number = ticketEntity.Number,
                IssuedAt = ticketEntity.IssuedAt
            }
        );
    }
}