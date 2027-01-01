namespace Server.Controllers;
using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class TicketsController: ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<TicketsController> _logger;

    public TicketsController(
        AppDbContext context, 
        ILogger<TicketsController> logger
    )
    {
        _context = context;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<TicketResponse>> IssueTicket(IssueTicketRequest request)
    {
        var existsRegistration = await _context.Registrations.FindAsync(request.RegistrationId);
        if (existsRegistration == null){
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

        _logger.LogInformation(
            "TicketIssued for registration {RegistrationId} with number {Number}, issued at {IssuedAt} at {Time}.",
            newTicket.RegistrationId,
            newTicket.Number,
            newTicket.IssuedAt,
            DateTime.UtcNow
        );

        return CreatedAtAction(
            nameof(GetTicketById),
            new { id = newTicket.Id },
            new TicketResponse{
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
                new {
                    message = "Ticket not found"
                }
            );
        }

        return Ok(
            new TicketResponse{
                Id = ticketEntity.Id,
                RegistrationId = ticketEntity.RegistrationId,
                Number = ticketEntity.Number,
                IssuedAt = ticketEntity.IssuedAt
            }
        );
    }
}