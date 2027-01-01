namespace Server.Controllers;
using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class ParticipantsController: ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<ParticipantsController> _logger;

    public ParticipantsController(
        AppDbContext context, 
        ILogger<ParticipantsController> logger
    )
    {
        _context = context;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<ParticipantResponse>> CreateParticipant(CreateParticipantRequest request)
    {
        var isParticipantExists = await _context.Participants.AnyAsync(p => 
            p.Email == request.Email
        );

        if (isParticipantExists)
        {
            return Conflict(
                $"Participant with Email {request.Email} already exists."
            );
        }

        var newParticipant = new Participant
        {
            Name = request.Name,
            Email = request.Email
        };

        _context.Participants.Add(newParticipant);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Created new participant {Name} with Email {Email} at {Time}.",
            newParticipant.Name,
            newParticipant.Email,
            DateTime.UtcNow
        );

        return CreatedAtAction(
            nameof(GetParticipantById),
            new { id = newParticipant.Id },
            new ParticipantResponse{
                Id = newParticipant.Id,
                Name = newParticipant.Name,
                Email = newParticipant.Email
            }
        );
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ParticipantResponse>> GetParticipantById(int id)
    {
        var participantEntity = await _context.Participants.FindAsync(id);
        if (participantEntity == null)
        {
            return NotFound(
                new {
                    message = "Participant not found"
                }
            );
        }

        return Ok(
            new ParticipantResponse{
                Id = participantEntity.Id,
                Name = participantEntity.Name,
                Email = participantEntity.Email
            }
        );
    }
}